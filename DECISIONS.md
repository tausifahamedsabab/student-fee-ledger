# Design decisions

## REST API shape (implemented)

Base route prefix: `/api`. Money is exchanged as JSON numbers that are
always whole-Taka integers (`long` on the server); discount percentages are
JSON numbers bound to `decimal`. Enum values are exchanged as names via
`JsonStringEnumConverter`. Errors are RFC 7807 ProblemDetails
(400/404/409/422 — see §5). The current surface (the enrollment model from
the first implementation was replaced by §15; per-endpoint details live in
the controllers/DTOs under `backend/src/Ledger.Api/`):

| Endpoint | Purpose | Success |
| --- | --- | --- |
| `POST /api/branches` | Create branch (+ its receipt counter, same transaction) | 201 |
| `GET /api/branches?page=&pageSize=` | List branches (cached, §18) | 200 paged |
| `GET /api/branches/{id}` | Get branch | 200 |
| `GET /api/branches/{branchId}/collections?date=YYYY-MM-DD` | Daily collection, canonical route (§26) | 200 |
| `POST /api/programs` | Create program + courses atomically (§18) | 201 |
| `GET /api/programs?page=&pageSize=` | List programs with embedded courses (cached, §18) | 200 paged |
| `GET /api/programs/{id}` | Get program with courses | 200 |
| `POST /api/courses` | Create course (`feeAmount`) | 201 |
| `GET /api/courses?programId=&page=&pageSize=` | List courses | 200 paged |
| `GET /api/courses/{id}` | Get course | 200 |
| `PATCH /api/courses/{id}` | Update current fee only (`{fee}`); snapshots untouched (§18) | 200 |
| `POST /api/students` | Admit student (§20) | 201 |
| `POST /api/admissions` | Admission alias — same service (§20) | 201 |
| `GET /api/students?branchId=&programId=&search=&page=&pageSize=` | Search/list projection (§21) | 200 paged |
| `GET /api/students/{id}` | Student details + payment history (§21) | 200 |
| `POST /api/payments` | Record payment (201 new / 200 idempotent replay) (§15, §22) | 201/200 |
| `GET /api/payments?studentId=` | List payments by student (400 without `studentId`) | 200 |
| `GET /api/payments/{id}` | Get payment (incl. reversal if any) | 200 |
| `POST /api/payments/{id}/reversal` | Fully reverse (canonical singular; `Idempotency-Key` header preferred) (§24) | 201/200 |
| `POST /api/payments/{id}/reversals` | Reversal alias — same handler (§24) | 201/200 |
| `GET /api/reports/daily-collection?branchId=&date=YYYY-MM-DD` | Daily collection, legacy alias of the canonical route (§26) | 200 |
| `GET /health`, `GET /health/ready`, `GET /health/live` | Readiness (DB+Redis) / liveness probes (§12) | 200 |

List responses use the envelope
`{ items, totalCount, page, pageSize, totalPages }` with `page` default 1,
`pageSize` default 20, clamped to 1..100 — except `GET /api/students`,
which validates page parameters strictly (§21). Swagger/OpenAPI is exposed
only in Development (§16).

## Decisions

1. **Admission is its own endpoint** (`POST /api/admissions`) rather than
   `POST /api/students`: admission atomically creates the student *and*
   their first enrollment with fee snapshots, which is a distinct use case
   from a bare student record. There is intentionally no plain
   `POST /api/students` yet to avoid two creation paths.
   *(Superseded in part by §20: `POST /api/students` is now the canonical
   admission route and `/api/admissions` the retained alias; the
   enrollment model itself was replaced by §15.)*
2. **Reversals are full-only** (`POST /api/payments/{id}/reversals` reverses
   the entire amount). Partial corrections are modelled as reversing the
   wrong payment and recording a new correct payment — both auditable.
3. **Daily collection semantics:** `totalCollectedAmount`/`postedCount`/
   `byMethod` include only non-reversed payments; reversed payments are
   reported separately (`reversedCount`/`reversedAmount`) and excluded from
   totals. The `date` parameter is an Asia/Dhaka business day, queried as
   the half-open UTC range [Dhaka midnight, next Dhaka midnight) via
   `Ledger.Domain.Services.DhakaDay` (fixed UTC+6; server timezone unused).
   *(Superseded by §26: totals are now gross/net — `totalCollectedAmount`
   sums payments received that day including same-day-reversed ones, and
   reversals are attributed by `reversed_at`.)*
4. **Student details** (`GET /api/students/{id}`) composes enrollments with
   per-enrollment `netPaidAmount` (payments minus reversals, from the
   database) and `outstandingAmount` (payable after discount minus net
   paid; negative means the student holds a credit from overpayment).
5. **Error mapping (RFC 7807):** validation → 400 (`ValidationException`
   and model-state errors carry an `errors` extension), missing references
   → 404 (`NotFoundException`), business-rule violations → 422
   (`DomainException`), unique/foreign-key and optimistic-concurrency
   conflicts → 409 (from PostgreSQL constraint violations `23505`/`23503`
   and EF concurrency exceptions). Unknown errors fall through to the
   default 500 ProblemDetails.
6. **Duplicate branch/course codes** are not pre-checked in services; the
   database unique indexes are the race-safe guard and surface as 409.
7. **Migrations:** the existing `InitialCreate` migration already matches
   the implemented model (verified with
   `dotnet ef migrations has-pending-model-changes`); implementing the API
   required no model changes, so no new migration was generated. The API
   does not auto-apply migrations on startup.
8. **Timestamps:** clients may optionally supply a received timestamp
   (named `enrolledAtUtc`/`paidAtUtc` in the first implementation; the
   current payment field is `receivedAtUtc`); values must have zero UTC
   offset or the request is rejected with 400. When omitted, the server
   clock (`IClock`, UTC) is used. No future-date or clock-skew validation
   is implemented on the backend (see §34).
9. **Frontend alignment (done):** the frontend now targets this API
   contract exactly — mock DTOs (`AcademicClass`, `FeeHead`,
   `discountBasisPoints`, payment method `Bank`, guardian/class fields)
   were replaced with the backend shapes (`Course`, `Enrollment` with
   `decimal DiscountPercent`, `BankTransfer`, minimal `Student`), mock
   data was deleted, and all pages call the real endpoints. The frontend
   displays server-computed totals/balances; its only local money math is
   formatting integer Taka and a clearly labelled admission preview.
   The API gained a CORS policy for the Vite origins
   (`Cors:AllowedOrigins`, default localhost:5173/4173).

10. **No authentication (deliberate):** neither the original assignment nor
    `AGENTS.md` requires auth, so none was invented. The API must only be
    exposed on trusted/localhost networks until auth is added. Related
    hardening applied in the final audit: Compose publishes ports on
    `127.0.0.1` only, committed credential strings are dev placeholders
    matching `.env.example` (real secrets come from the environment), the
    template WeatherForecast endpoint and other dead scaffolding were
    removed, and DB conflict responses are generic (no SQL details leak).
11. **Reversal concurrency:** two concurrent reversals of the same payment
    race on the unique index `ux_payment_reversals_payment_id`; exactly
    one commits and the loser surfaces as 409 (unique violation) or 422
    (domain guard) depending on timing — both are correct, PostgreSQL is
    the arbiter. Covered by a live integration test.
12. **Production configuration:** no credentials in committed config —
    connection strings come from `ConnectionStrings__*` environment
    variables (local Compose supplies dev placeholders from `.env`;
    `docker-compose.prod.yml` requires real values via `${VAR:?…}`
    guards). Startup migrations are opt‑in (`Database:AutoMigrate`,
    default `false`; the prod Compose file sets `true` — EF's PostgreSQL
    advisory lock serializes concurrent migrators). Health is split into
    `/health/live` (process only) and `/health/ready` (database + Redis
    checks) for platform probes.
13. **CORS:** explicit allowlist only, never a wildcard. Effective
    precedence in the current code (`Program.cs`): `Cors__AllowedOrigins`
    configuration (environment variable or appsettings) >
    `CORS_ALLOWED_ORIGINS` env var > the `Cors:AllowedOrigins` appsettings
    section > localhost Vite defaults. The prod Compose file requires the
    env var, so production is pinned to the deployed frontend origin;
    without any configuration the fallback is localhost origins only
    (fails closed for browsers).
14. **Hosting split:** frontend on Vercel (`frontend/vercel.json`: Vite
    build + SPA rewrite, API URL via build‑time `VITE_API_BASE_URL`) and
    API on any Docker host (multi‑stage `backend/Ledger.Api/Dockerfile`; prod Compose
    keeps PostgreSQL/Redis unpublished/internal, API port only). CI
    (GitHub Actions) builds/tests both and validates Compose + the API
    image, but never deploys.
15. **Required-schema alignment (supersedes the enrollment model):** the
    final required schema replaced `enrollments`/`enrollment_courses`
    with `programs` + `student_courses` and reshaped every table
    (`branches.code CHAR(3)`, `branch_receipt_counters.last_number`,
    `students` with stored snapshot totals and `NUMERIC(5,2)` discount,
    `payments.receipt_no CHAR(10)` + `idempotency_key`, reversals with
    `idempotency_key` and no stored amount). Consequences:
    - Per-course snapshots: each `student_courses` line freezes
      name/fee/discount/payable at admission; the discount is rounded
      **per line** (AwayFromZero), and student totals are the line sums.
      *(The per-line rounding was superseded by §20: discount is now
      computed once on the summed fees and allocated by largest
      remainder.)*
    - Receipt numbers are `<BRANCH3><7-digit sequence>` (e.g.
      `DHK0000041`), globally unique as `CHAR(10)`; the per-branch
      counter (gapless, transactional) still allocates the sequence.
    - Payments have no method/received-by columns in the required
      schema — payment method tracking and the daily by-method breakdown
      were removed from API and UI.
    - Due is calculated, never stored: `total_payable − SUM(non-reversed
      payments)`, validated inside the payment transaction under a
      student-row lock (`SELECT … FOR UPDATE`), before allocating a
      receipt number.
    - Idempotency: replays of a payment/reversal key return the original
      record (200) without burning a receipt number — including
      *concurrent* duplicates: the loser's transaction rolls back
      (PostgreSQL unique indexes arbitrate), the UnitOfWork translates
      SQLSTATE 23505 to `DuplicateKeyException` and clears the change
      tracker, and the service then replays the winner's record. Same
      key with a different payload is a 409 conflict. Payment creation
      locks the student row (`SELECT … FOR UPDATE`) before computing due
      (`total_payable − SUM(non-reversed payments)`) and allocating the
      receipt number, so concurrent payments cannot overpay; distinct-key
      concurrent reversals of one payment resolve to exactly one reversal
      (loser: 422 already-reversed).
    - Migration: the pre-production `InitialCreate` was replaced by a
      fresh baseline for the new schema after confirming the dev/test
      databases contained only generated test data (they were dropped
      and recreated; no deployed databases exist).
16. **B1 scaffold compatibility (additive aliases, no renames):**
    PostgreSQL reads `ConnectionStrings:Postgres` first, falling back to
    `ConnectionStrings:DefaultConnection`; Redis reads
    `Redis:ConnectionString` first, falling back to
    `ConnectionStrings:Redis` — existing Compose/CI/test configuration is
    untouched. Swagger UI (Swashbuckle) is Development‑only alongside the
    existing OpenAPI document. CORS precedence: `Cors__AllowedOrigins`
    (single comma‑separated env var, trimmed) > `CORS_ALLOWED_ORIGINS` >
    config section > localhost defaults. `BusinessRuleException`
    (Domain layer, derives from `DomainException`) is the named 422 type;
    both map consistently in the exception handler, and existing
    `DomainException` throws are preserved. Plain `GET /health` reports
    readiness (same checks as `/health/ready`); `/health/live` unchanged.
18. **B3 setup APIs + Redis list cache:** branch codes are now exactly
    three **numeric** digits (domain + FluentValidation; the frontend's
    letter-allowing input will surface the server's 400 field error until
    updated — frontend was out of scope). `POST /programs` creates the
    program and its courses atomically (`fee` must be positive);
    `PATCH /courses/{id}` updates only the current fee (snapshots are
    immutable rows). `GET /branches` and `GET /programs` are cached in
    Redis (`branches:all` / `programs:all`, JSON DTO payloads, TTL
    `Cache:DefaultTtlMinutes` default 5) with silent PostgreSQL fallback
    whenever Redis is unreachable; successful branch/program creation,
    course creation, and course fee updates invalidate the affected key
    only after the database commit succeeds. Redis remains cache-only —
    never a source of truth for financial data.
19. **End-to-end browser tests (Playwright):** one serial spec
    (`frontend/e2e/workflows.spec.ts`) drives the real UI against the
    real Docker Compose API/PostgreSQL — no mocked responses — on desktop
    Chromium and Pixel 7 projects. Tests share records created earlier in
    the run (branch → program/courses → admission → payment → reversal →
    daily report) with unique names/codes per run; nothing is deleted
    afterwards because the API intentionally has no delete endpoints.
    Two findings from building the suite: `AppLayout` no longer unmounts
    the page during background branch reloads (success feedback was being
    lost), and `getBranches` pages through all results instead of
    truncating at the server's 100-item page size (a selected branch
    could otherwise vanish once >100 branches exist). CI runs the suite
    in a dedicated job with failure artifacts uploaded.
20. **B4 admission fee calculation:** the total discount is computed once
    on the summed course fees (AwayFromZero) and allocated per course by
    the largest-remainder method (ties by original order) — this replaces
    the earlier per-line rounding, so per-course discounts always sum
    exactly to the student total. The pure `Ledger.Application.Fees.
    FeeCalculator` enforces admission-level rules (positive fees,
    discount 0–100 with ≤2 decimal places, checked arithmetic) and
    delegates the allocation math to the Domain primitive.
    `POST /api/students` is the admission endpoint (mobile must match
    `^01[3-9]\d{8}$`); the pre-existing `POST /api/admissions` route is
    kept for compatibility and shares the same service. Admission
    responses now include branch, program, course breakdown, and
    `initialDueAmount` (= server total payable).
28. **B10 Dockerfile location:** the API Dockerfile now lives at
    `backend/Ledger.Api/Dockerfile` (multi‑stage .NET 10 build, root
    build context preserved, non‑root `app` user, `EXPOSE 8080`). The old
    `backend/Dockerfile` was removed after every reference (both Compose
    files, CI image build, README/DECISIONS/AI_USAGE) was updated and the
    new path was verified to build and run healthy in both dev and
    production Compose stacks (Swagger enabled in Development only).
27. **B9 integration/concurrency coverage:** the seven roadmap scenarios
    are now all covered by live-PostgreSQL tests (`RoadmapScenarioTests`
    adds the exact 50-parallel-different-students and 10×200-vs-1000
    scenarios; scenarios 3–7 were already covered by the financial
    concurrency, counter, API, and B8 daily-collection suites).
    Testcontainers was assessed and **not** adopted: the existing
    environment-based workflow (`LEDGER_TEST_CONNECTION_STRING` +
    `LEDGER_TEST_REDIS_CONNECTION_STRING`, service containers in CI)
    already provides real databases without replacing working
    infrastructure. Database-backed tests use real `DbContext`s (never
    EF InMemory/mocks); fakes are confined to pure unit tests. New
    scenario tests repeat-green locally (3×).
26. **B8 daily collection semantics:** canonical route is
    `GET /api/branches/{branchId}/collections?date=YYYY-MM-DD`; the legacy
    `/api/reports/daily-collection` alias remains and returns identical
    data (shared service + shared date validation). Totals are now
    gross/net style: `totalCollectedAmount` = sum of payments *received*
    on the Dhaka day (previously posted‑only — documented change),
    `totalReversedAmount` = sum of reversals *made* that day by
    `reversed_at` on the original payment's branch (a payment received
    yesterday and reversed today counts only in today's reversals),
    `netAmount` = collected − reversed (may be negative),
    `receiptCount` = payments received that day. Legacy fields
    (`postedCount`, `reversedCount`, `reversedAmount`) are retained:
    postedCount still counts received‑and‑not‑reversed payments, and
    reversedAmount mirrors totalReversedAmount. Both lists are returned:
    `payments` and a separate `reversals` array projected in SQL.
24. **B7 payment reversal completion:** the canonical route is now the
    singular `POST /api/payments/{id}/reversal` (plural kept as alias,
    same handler). The idempotency key is taken from the
    `Idempotency-Key` header when present (must parse as a UUID, else
    400) and falls back to the body field for existing clients. The
    reversal transaction loads the payment, locks the student row
    (`SELECT … FOR UPDATE`), then re-reads reversal state by key and by
    payment before inserting — closing the read-after-commit race that
    failed CI run 48388711397 — with unique-index arbitration as the
    backstop. Reversal responses include student id and the updated
    `totalPaid`/`due`; original receipt numbers never change.
22. **B6 payment collection response:** the core collection flow
    (student lock → due validation → counter allocation → insert, one
    transaction; idempotent replay incl. concurrent duplicates) already
    existed from earlier milestones and was verified unchanged. B6
    enriched `POST /api/payments` responses with student/branch snapshots
    and the updated `totalPaid`/`due` after the payment (sent on both the
    201 and replay-200 paths; plain GETs leave them null). No schema,
    contract-break, or frontend changes.
21. **Student list/details read models (B5):** `GET /api/students` returns
    a superset list DTO (program/branch names, SQL-computed `totalPaid`
    excluding reversed payments, and calculated `due`) via a single
    EF projection with database paging (created_at desc, then id) —
    no payment rows are materialized to compute totals. Page/pageSize are
    validated (400) rather than clamped on this endpoint only. Student
    details add a payment-history projection (received_at desc, id desc;
    branch name, reversal reason/timestamp) alongside the existing
    snapshot/totals fields, which remain for frontend compatibility.
23. **CI failure fixes (B3/B4 runs):** (a) Concurrent duplicate reversals:
    if the loser reads the payment after the winner committed (so the
    in-transaction key pre-check missed), `ReversePaymentAsync` re-looks
    up the reversal by its idempotency key and replays the winner instead
    of surfacing "already been reversed" — covered by deterministic unit
    regression tests plus the live concurrency suite. (b) The E2E helper
    now generates three‑digit numeric branch codes (letters were rejected
    by the B3 validation), and the Setup program form collects a required
    first course (name + positive fee) to match the B3 `POST /programs`
    contract — program creation from the UI again works end‑to‑end.
29. **Frontend design alignment ("Dhaka Ledger"):** the React app was
    rebuilt to the supplied `design-reference/` system (5 slides + guideline)
    while keeping every B1–B10 backend contract: teal `#005C55` on
    `#F8F9FF`, Poppins/Commissioner/Source Code Pro + Material Symbols via
    the reference's Google Fonts links (no local font files were supplied),
    64px topbar + 240px sidebar shell, and reference layouts for Setup
    (tabs, expandable program cards, edit-fee modal, course-fee PATCH),
    New Admission (fee-summary preview, server-authoritative success
    panel), Students (list projection payable/paid/due, debounced search),
    Student Details (collect card + reverse modal; `Idempotency-Key` UUID
    generated on open, resent on retry, regenerated only after success),
    and Daily Collection (canonical branch route, gross/reversed/net,
    separate received/reversed tables). Where a slide assumed data the API
    does not send (daily payments' student name/mobile/program), the
    backend contract wins — no fabricated columns. `design-reference/`
    itself is not committed.
30. **Receipt format and why sequences are forbidden:** receipt numbers
    are `<branch code (3 digits)><sequence (7 digits, zero-padded)>`
    (e.g. `1010000042`), allocated from the per-branch
    `branch_receipt_counters` table with a single atomic
    `UPDATE … SET last_number = last_number + 1 … RETURNING last_number`
    **inside the same transaction** as the payment insert. PostgreSQL
    sequences are deliberately not used: a sequence increment is not
    rolled back when the surrounding transaction fails (over-due
    rejection, concurrent-duplicate loser, crash), which would burn
    numbers and break gaplessness; the counter row's increment rolls
    back with the transaction, and the row lock it takes serializes
    allocators across app instances. The formatted CHAR(10) is globally
    unique (unique index), so no cross-branch collision is possible even
    though sequences restart per branch.
31. **Payment concurrency lock order (one transaction):** (1) lock the
    student row (`SELECT … FOR UPDATE`) — serializes payments for that
    student so the due check cannot race; (2) recompute net paid and due
    under that lock and reject amounts above the due; (3) increment the
    branch receipt counter (row lock from the UPDATE) and insert the
    payment. Reversals follow the same order: read the payment, lock its
    student row, **then re-read reversal state by idempotency key and by
    payment** before inserting (§24) — re-reading after the lock closes
    the read-after-commit race where a loser had inspected state before
    the winner committed. Trade-off: allocations for one branch
    serialize on the counter row, so peak receipt throughput per branch
    is bounded by one short transaction at a time; that is accepted
    deliberately because gaplessness is a hard business rule and the
    critical section is a single indexed UPDATE + INSERT.
32. **Why Redis locks are not used for correctness:** any app instance
    can run concurrently, and distributed locks (expiry, clock skew,
    paused processes) can fail open. PostgreSQL row locks, unique
    indexes, and transactions are the arbitration mechanism; Redis is
    cache-only (§18, §33) and is never load-bearing for money movement.
33. **Idempotency:** every payment carries a required idempotency key
    (body field; the frontend also sends it as the `Idempotency-Key`
    header and reuses the same key across retries, regenerating it only
    when the form is reopened — see §29). A replay with the same key and
    the same payload (student/branch/amount) returns the original record
    with 200 and consumes no receipt number; the same key with a
    different payload is a 409 (`EnsureSamePaymentPayload`). Concurrent
    duplicates are arbitrated by the unique index on `idempotency_key`:
    the loser's transaction rolls back, the UnitOfWork translates
    SQLSTATE 23505 to `DuplicateKeyException`, and the service replays
    the winner. Reversal keys are UUIDs taken from the `Idempotency-Key`
    header when present (400 if malformed), else the body field (§24);
    the same key for a different payment is a 409, while distinct keys
    racing one payment resolve to exactly one reversal (unique index on
    `payment_id`), the loser replaying or receiving 422
    already-reversed.
34. **Cache scope, TTL, and why due is never cached:** only the two
    setup lists are cached (`branches:all`, `programs:all`, JSON DTOs),
    with TTL from `Cache:DefaultTtlMinutes` (default 5; invalid values
    fall back to 5). Keys are invalidated only **after** a successful
    database commit (branch create; program create; course create/fee
    update). When Redis is unconfigured the cache is a no-op, and every
    Redis failure is swallowed to a PostgreSQL read — availability of
    the cache never affects correctness. Balances, dues, payment
    history, and reports are never cached: due is calculated from the
    ledger under the student-row lock at payment time (§15), so a cached
    value could be stale exactly where money safety matters.
35. **Time handling:** stored timestamps are `timestamptz` in UTC.
    Business days are Asia/Dhaka calendar days via `DhakaDay`:
    `TimeZoneInfo` lookup of `Asia/Dhaka` with a fixed UTC+06:00 fallback
    zone (Bangladesh has had no DST since 2009, so the fallback is exact
    for current dates); the server's local timezone is never consulted.
    Daily reports use the half-open UTC range [Dhaka midnight, next
    Dhaka midnight) (§26). An explicitly supplied `receivedAtUtc` must
    have a zero UTC offset (400 otherwise); the frontend converts its
    `datetime-local` input (labelled Bangladesh time) to an ISO instant
    with an explicit `+06:00` offset. **No future-date or clock-skew
    policy is implemented**: the backend accepts any zero-offset instant
    (past or future); the UI discourages future received times
    client-side only. Backdating therefore relies on operator honesty
    until/unless a policy is added.
36. **Admission constraints, immutability, and payment branch source:**
    admission requires an existing branch/program, at least one course,
    positive course fees, a Bangladeshi mobile (`^01[3-9]\d{8}$`), and a
    discount of 0–100% with at most 2 decimal places (§20). Snapshots in
    `student_courses` (name, fee, discount, payable) and the stored
    student totals are immutable after admission; `PATCH /courses/{id}`
    changes only the course's current fee for future admissions (§18).
    The branch for a payment always comes from the request **and must
    equal the student's branch** (`DomainException` → 422 otherwise),
    and the receipt counter used is that (student's) branch's counter —
    a payment can therefore never be recorded against, or numbered by,
    another branch. Reversal attribution in daily reports likewise uses
    the original payment's `branch_id` (§26). The seven-secenario live
    concurrency suite (§27) proves these invariants under parallelism;
    it is a correctness suite, not a benchmark — **no throughput or
    latency capacity has been measured**, and the per-branch counter
    serialization noted in §31 bounds peak allocation rate per branch.
    Current production limitations are listed under “Production
    Improvements” below; none of those items is implemented today.

## Production Improvements (planned — not implemented)

The following are **future proposals**, recorded so they are not mistaken
for current behavior:

- **Authentication and role-based authorization** (beginner/operator
  roles, credential handling) — currently none (§10); required before
  any public exposure.
- **Audit logging** of operator actions (who collected/reversed what)
  beyond the ledger rows themselves.
- **Transactional outbox / event-driven integration** if downstream
  systems (receipt printing, notifications, accounting exports) ever
  need reliable side effects alongside payments.
- **Read replicas or reporting optimization** — only if daily-report or
  list queries measurably need it; current projections are single-query
  (§21, §26).
- **Monitoring and alerting** (metrics, tracing, uptime/readiness
  alerting on `/health/ready`).
- **Rate limiting** on write endpoints.
- **Backup/restore strategy with restore drills** (scheduled dumps/WAL,
  tested recovery) for the PostgreSQL volumes; none exists today.
- **CORS/host hardening** (§13): fail fast in Production when no origin
  is configured, and replace the permissive `AllowedHosts: *` default
  with the deployed hostnames.
- **Secret management** (platform secret store / rotation) instead of
  environment files on a single host.

37. **Branch due report aggregation:** `GET /api/branches/{id}/dues`
    aggregates in a single PostgreSQL query (raw SQL in
    `StudentRepository`, the same pattern as the receipt allocator): a
    per-student CTE computes due with the student-details formula, then
    groups by program counting/summing only positive dues. An EF
    `GroupBy` translation was attempted first and failed at runtime
    against live PostgreSQL (HTTP 500 in integration tests), so the
    explicit SQL form is kept — verified by the BranchDues integration
    tests (program grouping, reversal restoration, branch isolation,
    empty branch → 200 with zeros, unknown branch → 404, exact `long`
    arithmetic at 9×10¹²). `studentCount` means students with a positive
    outstanding due; programs with students but no positive dues appear
    as 0/0 rows. Nothing is cached (§34).
38. **Load-test isolation and measured baseline:** the k6 test
    (`loadtest/payments.js`) requires an explicit isolated-environment
    opt-in plus dedicated branch/student/run identifiers, rejects
    production-looking URLs, and never falls back to a default target.
    Test data is prepared through the public APIs only (large-payable
    students, one per VU) so business-rule rejections do not pollute the
    measurement; every iteration is a new payment with a unique
    `k6-<RUN_ID>-vu<VU>-it<ITER>` idempotency key, which doubles as the
    SQL correlation key for receipt-gap verification
    (`verify-receipts.sql`): count vs. k6 successes, distinct receipts,
    serial contiguity within the run's range, counter position.
    First measured run (December 2026, local Docker dev stack, k6 v2.4.0
    via the `grafana/k6` image): 100 VU × 60 s produced 2,146 successful
    payments and 0 failures at 34.3 req/s with median 2.85 s / p95
    7.23 s — the configured p95 smoke threshold was crossed. That latency
    is closed-loop queueing behind the per-branch counter row lock
    (§31) plus student-row locks on a single host; it is a baseline for
    regression comparison, not a capacity guarantee. The same run also
    exhausted PostgreSQL's default `max_connections` (100) through the
    API's Npgsql pool until the API container was restarted — pool/connection
    limits must be revisited before any larger run. Receipt-gap check:
    PASS (2,146 distinct serials 1–2146, 0 missing, counter 2146).

39. **Redis cache namespace isolation (F1):** cache keys are prefixed
    inside `RedisCacheService` with a deterministic namespace resolved
    in DI: an explicit `Cache:Namespace` configuration wins; otherwise
    a `db<hash>:` prefix derived from the PostgreSQL connection string
    (same database → same prefix across instances/restarts, different
    databases → different prefixes); otherwise `default:`. Logical keys
    (`branches:all`/`programs:all`), TTL, serialization, and invalidation
    are unchanged within a namespace. This matters because integration
    tests use a separate test database: before isolation, test fixtures
    populated the shared Redis with test-database rows that the
    application (different database, same Redis) then served — verified
    live in the submission check, where a phantom cached branch appeared
    against an empty application database. Integration factories now set
    an explicit `integration-tests` namespace, and a cross-database
    regression test proves two namespaces sharing one Redis cannot read
    each other's entries. Production behaviour is unchanged apart from
    the key prefix.

40. **Development port bindings (R2):** the development Compose file binds
    PostgreSQL, Redis, and API host ports explicitly to `127.0.0.1`
    (configurable via `POSTGRES_PORT`/`REDIS_PORT`/`API_PORT`), so the
    data services — which use committed development placeholder
    credentials — are unreachable from the LAN. The API was already
    loopback-bound; PostgreSQL/Redis previously published on all
    interfaces, contradicting the loopback-only statements in §10 and
    the README (now accurate). Production Compose is unchanged: it
    publishes only the API port (all interfaces, for the TLS-terminating
    reverse proxy/provider in front of it) and keeps PostgreSQL/Redis
    internal-only with environment-required secrets. CI asserts the
    rendered development config contains exactly three loopback-bound
    published ports.

41. **Connection pool sizing (R4):** with no explicit settings, the API's
    Npgsql pool defaulted to 100 connections against PostgreSQL's default
    `max_connections=100` (97 usable after the superuser reserve) — the
    API alone could saturate the server, which was observed live during
    the k6 run (new connections refused until the API restarted). Both
    Compose files now set PostgreSQL `max_connections=200` (startup
    parameter; existing volumes unaffected) and cap the API pool at
    `Maximum Pool Size=50`. Sizing rule for more instances:
    `instances × pool ≤ max_connections − reserve` (keep ≥50 headroom
    for admin/test connections). DbContext lifetime (scoped per request)
    and transaction scope were audited and are correct: connections are
    borrowed only for queries/transactions, and payment transactions
    hold the student/counter locks only for the short lock→validate→
    allocate→insert sequence. Integration tests share one in-process
    Npgsql pool per connection string and run serialized
    (`DisableTestParallelization`), so their default-sized pool stays
    well below the raised server limit. No application code changed.

42. **Production deployment hardening:** the production Compose file binds
    the API port to `127.0.0.1` (same-host TLS-terminating reverse proxy
    assumed; PostgreSQL/Redis remain internal-only), and the API now
    fails fast at startup in Production when no CORS origin is configured
    via environment (`Cors__AllowedOrigins`/`CORS_ALLOWED_ORIGINS`)
    instead of silently using the development localhost defaults shipped
    in appsettings. Forwarded headers are honored only when
    `Deployment:TrustedProxyIps` explicitly lists trusted proxy IPs
    (env `TRUSTED_PROXY_IPS`); otherwise they are ignored. Authentication
    remains unimplemented (§10) and is out of assignment scope for this assignment (see §10); for real multi-user production it would be added before public
    multi-user exposure; backup/restore procedures are documented in the
    README (pg_dump before deploy; never `down -v`).

43. **Route aliases, optional idempotency keys, per-run test databases:**
    every controller is reachable both under `/api/...` (frontend) and
    without the prefix (assignment-specified paths such as
    `POST /payments`) via a second `[Route]` attribute — one handler, no
    duplicated logic. Payment collection treats the idempotency key as
    optional: a supplied key (header preferred, body fallback, ≤100
    chars) keeps exact replay/409 semantics; with no key the server
    generates a fresh Guid per request (normal creation, never replayed).
    Reversals likewise accept a missing key (server-generated per
    attempt) while a supplied key must be a UUID (400 otherwise) and
    keeps replay behavior; the one-reversal-per-payment guarantee is
    unchanged (unique index + post-lock checks). Integration tests now
    create a uniquely named disposable PostgreSQL database per test
    process from `LEDGER_TEST_CONNECTION_STRING` (dropped at exit),
    because a long-lived shared test database eventually exhausts the
    3-digit branch-code space; test classes remain serialized.

44. **Load-test distribution, counter trade-off, post-tuning rerun:** the
    k6 workload (`loadtest/payments.js`) sends all 100 VUs to **one**
    dedicated branch, each VU pinned to its own prepared student
    (100 students, round-robin by VU id), amount 100, unique idempotency
    keys per iteration. Receipt allocation therefore serializes on the
    single per-branch counter row (§31): gapless numbering is a hard
    business rule, so this serialization is accepted deliberately — the
    critical section is one indexed UPDATE + INSERT, and measured
    throughput (~33 req/s closed-loop on a single Docker host) is the
    price of that guarantee, not an accident. A post-pool-tuning rerun
    (December 2026, `max_connections=200`, API pool 50, fresh-clone
    stack) measured 2,035 successes / 0 failures at 32.5 req/s, median
    2.77 s, p95 5.52 s, receipt-gap PASS (serials 1–2035). Compared with
    the pre-tuning baseline (2,146 / 34.3 req/s / p95 7.23 s) this is
    within run-to-run variance; **no improvement is claimed** — the
    tuning (§41) prevents connection exhaustion, it does not raise the
    counter-serialized ceiling.
