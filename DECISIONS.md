# Design decisions

## REST API shape (implemented)

Base route prefix: `/api`. Money is exchanged as JSON numbers that are
always whole-Taka integers (`long` on the server); discount percentages are
JSON numbers bound to `decimal`. Enum values (`PaymentMethod`,
`EnrollmentStatus`) are exchanged as names via `JsonStringEnumConverter`.

| Endpoint | Purpose | Success |
| --- | --- | --- |
| `POST /api/branches` | Create branch (+ its receipt counter, same transaction) | 201 |
| `GET /api/branches?activeOnly=&page=&pageSize=` | List branches | 200 paged |
| `GET /api/branches/{id}` | Get branch | 200 |
| `POST /api/courses` | Create course for a branch | 201 |
| `GET /api/courses?branchId=&activeOnly=&page=&pageSize=` | List courses | 200 paged |
| `GET /api/courses/{id}` | Get course | 200 |
| `POST /api/admissions` | Admit student + first enrollment (fee snapshots) atomically | 201 |
| `GET /api/students?branchId=&search=&page=&pageSize=` | Search students (name/code/phone) | 200 paged |
| `GET /api/students/{id}` | Student details incl. enrollments + net-paid/outstanding | 200 |
| `POST /api/enrollments` | Enroll an existing student in courses | 201 |
| `GET /api/enrollments?studentId=&branchId=&status=&page=&pageSize=` | List enrollments | 200 paged |
| `GET /api/enrollments/{id}` | Get enrollment with courses + computed totals | 200 |
| `POST /api/enrollments/{id}/courses` | Add a course (snapshots current fee) | 201 |
| `POST /api/enrollments/{id}/cancel` | Cancel enrollment | 200 |
| `POST /api/payments` | Record payment (transactional gapless receipt number) | 201 |
| `GET /api/payments?enrollmentId=` | List payments of an enrollment | 200 |
| `GET /api/payments/{id}` | Get payment (incl. reversal if any) | 200 |
| `POST /api/payments/{id}/reversals` | Fully reverse a payment (original row untouched) | 201 |
| `GET /api/reports/daily-collection?branchId=&date=YYYY-MM-DD` | Daily collection for a Dhaka business day | 200 |

List responses use the envelope
`{ items, totalCount, page, pageSize, totalPages }` with `page` default 1,
`pageSize` default 20, clamped to 1..100.

## Decisions

1. **Admission is its own endpoint** (`POST /api/admissions`) rather than
   `POST /api/students`: admission atomically creates the student *and*
   their first enrollment with fee snapshots, which is a distinct use case
   from a bare student record. There is intentionally no plain
   `POST /api/students` yet to avoid two creation paths.
2. **Reversals are full-only** (`POST /api/payments/{id}/reversals` reverses
   the entire amount). Partial corrections are modelled as reversing the
   wrong payment and recording a new correct payment — both auditable.
3. **Daily collection semantics:** `totalCollectedAmount`/`postedCount`/
   `byMethod` include only non-reversed payments; reversed payments are
   reported separately (`reversedCount`/`reversedAmount`) and excluded from
   totals. The `date` parameter is an Asia/Dhaka business day, queried as
   the half-open UTC range [Dhaka midnight, next Dhaka midnight) via
   `Ledger.Domain.Services.DhakaDay` (fixed UTC+6; server timezone unused).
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
8. **Timestamps:** clients may optionally supply `enrolledAtUtc` /
   `paidAtUtc`; values must have zero UTC offset or the request is rejected
   with 400. When omitted, the server clock (`IClock`, UTC) is used.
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
13. **CORS:** explicit allowlist only. Precedence:
    `CORS_ALLOWED_ORIGINS` env var (comma‑separated) >
    `Cors:AllowedOrigins` config > localhost Vite defaults. The prod
    Compose file requires the env var.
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
