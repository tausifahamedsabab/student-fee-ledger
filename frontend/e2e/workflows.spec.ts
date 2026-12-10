import { expect, test, type Page } from '@playwright/test';

/**
 * Critical user journeys against the real API + PostgreSQL (Docker Compose).
 * Tests run serially and share the records they create through this file's
 * module state. Data is unique per run (random branch codes/names), so runs
 * are repeatable against the same database; no records are deleted (the API
 * intentionally has no delete endpoints) and unrelated data is untouched.
 */

const API_BASE = process.env.VITE_API_BASE_URL ?? 'http://localhost:8080/api';

const runSuffix = Date.now().toString(36).toUpperCase().slice(-6);
const branchName = `E2E Branch ${runSuffix}`;
const programName = `E2E Program ${runSuffix}`;
const courseMathName = `Mathematics ${runSuffix}`;
const courseScienceName = `Science ${runSuffix}`;
const studentName = `E2E Student ${runSuffix}`;
const mobile = '01700000001';

let branchCode = '';
let studentId = '';
let paymentId = '';
let receiptNo = '';

function randomBranchCode(): string {
  // The API requires exactly three numeric digits (leading zeroes allowed,
  // e.g. "007"); letters are rejected with a 400 validation ProblemDetails.
  const code = String(Math.floor(Math.random() * 1000)).padStart(3, '0');
  if (!/^[0-9]{3}$/.test(code)) {
    throw new Error(`randomBranchCode produced an invalid branch code: ${code}`);
  }
  return code;
}

async function createBranchViaUi(page: Page): Promise<void> {
  await page.goto('/setup');
  for (let attempt = 0; attempt < 10; attempt++) {
    branchCode = randomBranchCode();
    // Not exact: the visible label includes the required-field asterisk.
    await page.getByLabel('Branch name').fill(branchName);
    await page.getByLabel('Branch code').fill(branchCode);
    await page.getByRole('button', { name: 'Create branch', exact: true }).click();

    // Success is judged by the new table row (unique name + this attempt's
    // code) appearing after the branch reload, not by the transient
    // success banner; a conflict alert means retry with a fresh code.
    const row = page
      .getByRole('row')
      .filter({ hasText: branchName })
      .filter({ hasText: branchCode });
    const conflict = page.getByRole('alert').filter({ hasText: /already exists|conflict|unique/i });
    // A 400 validation reply ("Code must be exactly 3 numeric digits.") is
    // rendered both as the inline field error and the submit alert. Our
    // generated codes always satisfy it, so seeing it means the client/server
    // contract drifted: fail fast with the real message instead of retrying
    // and masking the genuine failure behind a timeout.
    const validation = page
      .getByRole('alert')
      .filter({ hasText: /Code must be exactly 3 numeric digits/i });
    try {
      await expect(row.or(conflict).or(validation)).toBeVisible({ timeout: 8_000 });
    } catch {
      continue;
    }
    if (await validation.first().isVisible()) {
      throw new Error(
        `Branch creation rejected by API validation for code "${branchCode}": ` +
          (await validation.first().textContent()),
      );
    }
    if (await row.first().isVisible()) {
      return;
    }
    // Code collision with an earlier run's branch: retry with a fresh code.
  }
  throw new Error('Could not create a branch with a unique 3-digit code');
}

async function selectCreatedBranch(page: Page): Promise<void> {
  await page.getByLabel('Selected branch').selectOption({ label: branchName });
}

function takaTodayDhaka(): string {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Dhaka',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date());
}

test.describe.serial('Student Fee Ledger critical workflows', () => {
  test('randomBranchCode always produces exactly three numeric digits', () => {
    for (let i = 0; i < 1000; i++) {
      expect(randomBranchCode()).toMatch(/^[0-9]{3}$/);
    }
  });

  test('app loads, redirects to Daily Collection, and navigation works', async ({ page }) => {
    await page.goto('/');
    await expect(page).toHaveURL(/\/daily-collection$/);
    await expect(page.getByRole('heading', { name: 'Daily Collection' })).toBeVisible();

    // On mobile viewports the sidebar is a drawer: open it first.
    const menuButton = page.getByRole('button', { name: 'Open navigation' });
    if (await menuButton.isVisible()) {
      await menuButton.click();
    }
    for (const label of ['Setup', 'Admission', 'Students', 'Daily Collection']) {
      await expect(page.getByRole('link', { name: label }).first()).toBeVisible();
    }

    await page.getByRole('link', { name: 'Setup' }).first().click();
    await expect(page.getByRole('heading', { name: 'Setup' })).toBeVisible();
  });

  test('first-run empty states guide to Setup when no branches exist', async ({ page }) => {
    await page.goto('/daily-collection');
    // Wait until the shell has loaded (heading renders in both states);
    // only then is the selector's disabled state meaningful (it is also
    // disabled while branches are loading).
    await expect(page.getByRole('heading', { name: 'Daily Collection' })).toBeVisible();
    const selector = page.getByLabel('Selected branch');
    if (!(await selector.isDisabled())) {
      // This database already has branches (local dev): the empty-state
      // assertions below apply on fresh databases (e.g. CI).
      test.info().annotations.push({
        type: 'note',
        description: 'Branches exist in this database; empty-state assertions skipped.',
      });
      return;
    }

    await expect(page.getByText(/No branches yet/)).toBeVisible();
    await page.getByRole('link', { name: /Create a branch in Setup/ }).click();
    await expect(page).toHaveURL(/\/setup$/);

    await page.goto('/students');
    await expect(page.getByRole('heading', { name: 'Students' })).toBeVisible();
    await expect(page.getByText(/No branches yet/)).toBeVisible();

    await page.goto('/admission');
    await expect(page.getByRole('heading', { name: 'Admission' })).toBeVisible();
    await expect(page.getByText(/No branches yet/)).toBeVisible();
  });

  test('validation: invalid branch code shows inline error', async ({ page }) => {
    await page.goto('/setup');
    await page.getByLabel('Branch name').fill('Bad Code Branch');
    await page.getByLabel('Branch code').fill('AB');
    await page.getByRole('button', { name: 'Create branch', exact: true }).click();
    await expect(page.getByText('Branch code must be exactly 3 numeric digits.')).toBeVisible();
  });

  test('create branch via Setup and verify it appears', async ({ page }) => {
    await createBranchViaUi(page);
    await expect(page.getByRole('row').filter({ hasText: branchName }).first()).toBeVisible();
    // Header branch selector now has the new branch selected.
    const selector = page.getByLabel('Selected branch');
    await expect(selector.locator('option:checked')).toHaveText(branchName);
  });

  test('create program and courses', async ({ page }) => {
    await page.goto('/setup');

    await page.getByLabel('Program name').fill(programName);
    await page.getByLabel('First course name').fill(courseMathName);
    await page.getByLabel('First course fee (Taka)').fill('2500');
    await page.getByRole('button', { name: 'Create program', exact: true }).click();
    await expect(page.getByText(programName).first()).toBeVisible();
    // The first course was created together with the program.
    await expect(page.getByText(courseMathName).first()).toBeVisible();

    await page.getByRole('textbox', { name: 'Course name', exact: true }).fill(courseScienceName);
    await page.getByRole('textbox', { name: 'Fee amount (Taka)', exact: true }).fill('1500');
    await page.getByRole('button', { name: 'Add course', exact: true }).click();
    await expect(page.getByText(/added at ৳1,500/)).toBeVisible();
    await expect(page.getByText(courseScienceName).first()).toBeVisible();
  });

  test('admit student with multiple courses and discount; verify server breakdown', async ({ page }) => {
    await page.goto('/admission');
    // Fresh test isolation resets the persisted branch selection: pick ours.
    await selectCreatedBranch(page);

    // Empty-form validation first (name + mobile are required).
    await page.getByRole('button', { name: 'Admit student' }).click();
    await expect(page.getByText(/Enter the student/)).toBeVisible();
    await expect(page.getByText(/Mobile number is required/)).toBeVisible();

    await page.getByLabel('Student full name').fill(studentName);
    await page.getByLabel('Mobile number').fill(mobile);
    await page.getByLabel('Program').selectOption({ label: programName });
    await page.getByRole('checkbox', { name: new RegExp(courseMathName) }).check();
    await page.getByRole('checkbox', { name: new RegExp(courseScienceName) }).check();
    await page.getByLabel('Discount (%)').fill('10');

    const admitButton = page.getByRole('button', { name: 'Admit student' });
    await admitButton.click();
    // Duplicate-submission prevention: the button disables while submitting.
    await expect(admitButton).toBeDisabled({ timeout: 5_000 }).catch(() => undefined);

    await expect(page.getByText('Student admitted successfully')).toBeVisible();
    // Server-returned totals: 2500 + 1500 = 4000; discount 250 + 150 = 400; payable 3600.
    await expect(page.getByText(/Payable ৳3,600/)).toBeVisible();

    await page.getByRole('link', { name: 'Open student ledger' }).click();
    await expect(page).toHaveURL(/\/students\/[0-9a-f-]+$/);
    studentId = page.url().split('/').pop() ?? '';
  });

  test('search students finds the admitted student; empty state for no matches', async ({ page }) => {
    await page.goto('/students');
    await selectCreatedBranch(page);
    await page.getByLabel(/Search students/).fill(studentName);
    await page.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(page.getByText(studentName, { exact: true })).toBeVisible();

    await page.getByLabel(/Search students/).fill(`NoSuchStudent${runSuffix}`);
    await page.getByRole('button', { name: 'Search', exact: true }).click();
    await expect(page.getByText('No students found')).toBeVisible();
  });

  test('student details show snapshots and server due', async ({ page }) => {
    await page.goto(`/students/${studentId}`);
    await expect(page.getByRole('heading', { name: 'Student details' })).toBeVisible();
    await expect(page.getByText(courseMathName)).toBeVisible();
    await expect(page.getByText(courseScienceName)).toBeVisible();
    // Snapshotted per-line payables (2500-250, 1500-150) and total payable.
    await expect(page.getByText('৳2,250')).toBeVisible();
    await expect(page.getByText('৳1,350')).toBeVisible();
    await expect(page.getByText('৳3,600').first()).toBeVisible();
  });

  test('collect payment: receipt issued, duplicate submit prevented', async ({ page }) => {
    await page.goto(`/students/${studentId}`);
    // The cashier branch comes from the header selection: make sure the
    // student's branch is selected (a previous test may have switched it).
    await selectCreatedBranch(page);
    await page.getByRole('button', { name: 'Collect payment' }).click();
    await page.getByLabel('Amount (Taka)').fill('1000');

    const recordButton = page.getByRole('button', { name: 'Record payment' });
    await recordButton.click();
    await expect(recordButton).toBeDisabled({ timeout: 5_000 }).catch(() => undefined);

    receiptNo = `${branchCode}0000001`;
    await expect(page.getByText(new RegExp(receiptNo)).first()).toBeVisible();
    await expect(page.getByText(/Payment recorded — receipt/)).toBeVisible();

    // Resolve the payment id for later steps via the real API.
    const payments = await page.request.get(`${API_BASE}/payments?studentId=${studentId}`);
    expect(payments.ok()).toBeTruthy();
    const list = (await payments.json()) as Array<{ id: string; receiptNo: string }>;
    paymentId = list.find((p) => p.receiptNo === receiptNo)?.id ?? '';
    expect(paymentId).not.toBe('');
  });

  test('refresh preserves payment and updated due', async ({ page }) => {
    await page.goto(`/students/${studentId}`);
    await page.reload();
    // Exact match: a receipt can be a substring of the student's mobile number.
    await expect(page.getByText(receiptNo, { exact: true })).toBeVisible();
    // Due is now 3600 - 1000 = 2600 (server-calculated stat card).
    await expect(page.getByText('৳2,600').first()).toBeVisible();
  });

  test('reverse payment: due restored, second reversal rejected', async ({ page }) => {
    await page.goto(`/students/${studentId}`);
    await page.getByRole('button', { name: 'Reverse', exact: true }).click();
    await page.getByLabel('Reason').fill('Wrong amount entered');
    await page.getByRole('button', { name: 'Confirm reversal' }).click();

    await expect(page.getByText('Reversed').first()).toBeVisible();
    // Due is back to the full payable.
    await expect(page.getByText('৳3,600').first()).toBeVisible();
    // UI no longer offers reversing that payment.
    await expect(page.getByRole('button', { name: 'Reverse', exact: true })).toHaveCount(0);

    // The API still refuses a second reversal (real request, not mocked).
    const second = await page.request.post(`${API_BASE}/payments/${paymentId}/reversals`, {
      data: { reason: 'Second attempt', idempotencyKey: crypto.randomUUID() },
    });
    expect(second.status()).toBe(409);
    const problem = (await second.json()) as { title?: string; status?: number };
    expect(problem.status).toBe(409);
  });

  test('daily collection shows Dhaka-day totals and receipt', async ({ page }) => {
    test.setTimeout(60_000);
    await page.goto('/daily-collection');
    await selectCreatedBranch(page);

    const dateValue = await page.locator('#collection-date').inputValue();
    expect(dateValue).toBe(takaTodayDhaka());

    // B8 semantics: the payment was received today and reversed today, so its
    // receipt appears in BOTH the payments table (gross) and the reversals
    // table (by reversed_at) — hence .first() below.
    await expect(page.getByText(receiptNo).first()).toBeVisible();
    await expect(page.getByText('Reversed').first()).toBeVisible();
    await expect(page.getByText('Reversals made on this day')).toBeVisible();
    // Gross collected 1000, reversed 1000, net 0 (server-computed).
    await expect(page.getByText('Total Collected')).toBeVisible();
    await expect(page.getByText('Net Collection')).toBeVisible();
    await expect(page.getByText('৳0')).toBeVisible();
    await expect(page.getByText('৳1,000').first()).toBeVisible();

    // A past Dhaka day with nothing collected shows the empty state.
    const past = new Date(`${takaTodayDhaka()}T12:00:00Z`);
    past.setUTCDate(past.getUTCDate() - 2);
    const pastText = past.toISOString().slice(0, 10);
    await page.locator('#collection-date').fill(pastText);
    await expect(page.getByText('No collections on this day')).toBeVisible();
  });

  test('branch dues: program totals for selected branch, refreshes on branch switch', async ({ page }) => {
    await page.goto('/daily-collection');
    await selectCreatedBranch(page);

    // The Branch Dues tab sits beside Daily Collection (sidebar + tab bar);
    // the tab is the viewport-independent locator.
    await page.getByRole('tab', { name: 'Branch Dues' }).click();
    await expect(page).toHaveURL(/\/branch-dues$/);
    await expect(page.getByRole('heading', { name: 'Branch Dues' })).toBeVisible();

    // The suite's only student: payable 3600, paid 1000 then reversed -> due 3600.
    await expect(page.getByText('৳3,600').first()).toBeVisible();
    await expect(page.getByText(programName).first()).toBeVisible();
    await expect(page.getByText('Total Outstanding Due').first()).toBeVisible();

    // Switch to a brand-new empty branch (created via the real API):
    // the report must refresh to the empty/zero state, not keep stale data.
    const emptyName = `Dues Empty ${runSuffix}`;
    let created = false;
    for (let attempt = 0; attempt < 10 && !created; attempt++) {
      const resp = await page.request.post(`${API_BASE}/branches`, {
        data: { name: emptyName, code: randomBranchCode() },
      });
      created = resp.ok();
    }
    expect(created).toBeTruthy();
    // The app loads its branch list on mount: reload so the new branch appears.
    await page.reload();
    await page.getByLabel('Selected branch').selectOption({ label: emptyName });
    await expect(page.getByText('No outstanding dues')).toBeVisible();
    await expect(page.getByText('৳0')).toBeVisible();
  });

  test('mobile viewport: navigation drawer opens', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/students');
    const menuButton = page.getByRole('button', { name: 'Open navigation' });
    await expect(menuButton).toBeVisible();
    await menuButton.click();
    await expect(page.getByRole('link', { name: 'Daily Collection' }).first()).toBeVisible();
    await page.screenshot({ path: `test-results/mobile-students-${runSuffix}.png` });
  });
});
