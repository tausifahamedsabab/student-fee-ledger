// Student Fee Ledger — k6 payment load test (100 VU, 60 s).
//
// SAFETY: this script refuses to run unless every guard below passes.
//   - LOADTEST_API_BASE_URL    dedicated TEST api origin (no default)
//   - LOADTEST_BRANCH_ID       dedicated test branch (no default)
//   - LOADTEST_STUDENT_IDS     comma-separated prepared student ids (no default)
//   - LOADTEST_RUN_ID          unique id for this run; embedded in every
//                              idempotency key so receipts can be verified
//                              in SQL afterwards (no default)
//   - LOADTEST_CONFIRM_ISOLATED must be exactly "true" (explicit opt-in)
// Production-looking URLs (containing "prod") are rejected. There is no
// authentication in the application today, so no token is sent; if auth is
// added later, pass it via a test-only secret env var — never commit it.
//
// Test data: prepare >=100 students in the dedicated branch, each with a
// large outstanding payable (see prepare.ps1), so valid payments never hit
// the due limit. Each VU is pinned to one student (round-robin), every
// iteration is a genuinely new payment with a unique idempotency key of
// the form: k6-<RUN_ID>-vu<VU>-it<ITER> (retries are not performed, so a
// key is never reused for a different request).
//
// Run (example, PowerShell; see README "k6 Load Test"):
//   k6 run --summary-export loadtest/results/summary.json loadtest/payments.js

import http from 'k6/http';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

const RAW_BASE = (__ENV.LOADTEST_API_BASE_URL || '').trim();
const BRANCH_ID = (__ENV.LOADTEST_BRANCH_ID || '').trim();
const RUN_ID = (__ENV.LOADTEST_RUN_ID || '').trim();
const CONFIRM = (__ENV.LOADTEST_CONFIRM_ISOLATED || '').trim();
const STUDENT_IDS = (__ENV.LOADTEST_STUDENT_IDS || '')
  .split(',')
  .map((s) => s.trim())
  .filter((s) => s.length > 0);
const AMOUNT = parseInt(__ENV.LOADTEST_AMOUNT || '100', 10);

function fail(message) {
  throw new Error(`[loadtest] REFUSING TO RUN: ${message}`);
}

if (!RAW_BASE) fail('LOADTEST_API_BASE_URL is not set (no default; production must never be targeted implicitly).');
if (/prod/i.test(RAW_BASE)) fail(`LOADTEST_API_BASE_URL looks like production: ${RAW_BASE}`);
if (CONFIRM !== 'true') fail('LOADTEST_CONFIRM_ISOLATED=true is required to confirm an isolated test environment.');
if (!BRANCH_ID) fail('LOADTEST_BRANCH_ID is not set (dedicated test branch required).');
if (!RUN_ID) fail('LOADTEST_RUN_ID is not set (required to correlate receipts after the run).');
if (RUN_ID.length > 40) fail('LOADTEST_RUN_ID is too long (idempotency keys are capped at 100 chars).');
if (!STUDENT_IDS.length) fail('LOADTEST_STUDENT_IDS is empty (prepare test students first, see prepare.ps1).');
if (!Number.isInteger(AMOUNT) || AMOUNT <= 0) fail(`LOADTEST_AMOUNT must be a positive whole-Taka integer, got: ${__ENV.LOADTEST_AMOUNT}`);

const BASE_URL = RAW_BASE.replace(/\/+$/, '').endsWith('/api')
  ? RAW_BASE.replace(/\/+$/, '')
  : `${RAW_BASE.replace(/\/+$/, '')}/api`;

console.log(`[loadtest] target=${BASE_URL} branch=${BRANCH_ID} students=${STUDENT_IDS.length} run=${RUN_ID} amount=${AMOUNT}`);

export const options = {
  scenarios: {
    payments: {
      executor: 'constant-vus',
      vus: 100,
      duration: '60s',
    },
  },
  thresholds: {
    // Valid payments should essentially never fail; 5% leaves headroom for
    // local single-host jitter while still failing a visibly broken run.
    http_req_failed: ['rate<0.05'],
    // Generous ceiling for Docker-on-a-shared-host to catch pathological
    // (>2 s) p95 regressions, not a production SLO.
    http_req_duration: ['p(95)<2000'],
    successful_payments: ['count>0'],
  },
};

const successfulPayments = new Counter('successful_payments');
const businessRuleErrors = new Counter('business_rule_errors'); // HTTP 422 (ProblemDetails status)
const infrastructureErrors = new Counter('infrastructure_errors'); // network / 5xx / other

export default function () {
  const studentId = STUDENT_IDS[(__VU - 1) % STUDENT_IDS.length];
  const idempotencyKey = `k6-${RUN_ID}-vu${__VU}-it${__ITER}`;
  if (idempotencyKey.length > 100) {
    infrastructureErrors.add(1);
    return;
  }

  const payload = JSON.stringify({
    studentId,
    branchId: BRANCH_ID,
    amount: AMOUNT,
    idempotencyKey,
  });

  const res = http.post(`${BASE_URL}/payments`, payload, {
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': idempotencyKey,
    },
    tags: { name: 'create_payment' },
  });

  check(res, {
    'payment created (201)': (r) => r.status === 201,
    'receipt number present': (r) => {
      try {
        return JSON.parse(r.body).receiptNo !== undefined;
      } catch (e) {
        return false;
      }
    },
  });

  if (res.status === 201) {
    successfulPayments.add(1);
    return;
  }

  // Distinguish business-rule rejections (ProblemDetails status 422 —
  // e.g. due exhausted: a test-data problem, not infrastructure) from
  // transport/5xx failures.
  let problemStatus = res.status;
  try {
    const body = JSON.parse(res.body);
    if (typeof body.status === 'number') problemStatus = body.status;
  } catch (e) {
    // non-JSON body: keep the HTTP status
  }
  if (problemStatus === 422) {
    businessRuleErrors.add(1);
  } else {
    infrastructureErrors.add(1);
  }
}
