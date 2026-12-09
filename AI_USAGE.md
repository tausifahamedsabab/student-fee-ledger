# AI usage record

This project was built with AI assistance (Muse Spark via OpenCode; design
slides supplied externally, produced with Google Stitch), directed
task-by-task by a human using written specifications. This file records what
the tools were used for, how the work was verified, and the mistakes that
were caught. Detail lives in `notes/ai-mistakes.md`; architecture rationale
lives in `DECISIONS.md`.

## Tools

- **OpenCode** (Muse Spark) — code implementation, test writing/debugging,
  running the verification suites, and documentation drafting.
- **Google Stitch** — the supplied design-reference slides
  (`design-reference/`, untracked) and design-system guideline that the
  frontend was aligned to. No Stitch-generated code was committed; the
  React implementation was written against the slides.

## Use cases

- **Project scaffolding and boilerplate** — initial React/Vite frontend
  foundation and the .NET Clean Architecture (Domain/Application/
  Infrastructure/Api) skeleton, EF Core configurations, and Docker files.
- **Backend implementation assistance** — setup/admission/student/payment/
  reversal/daily-report services, transactional receipt allocation,
  idempotency and locking design, RFC 7807 error mapping, Redis list cache.
- **Test creation and debugging** — backend unit tests, live-PostgreSQL
  concurrency/integration suites (B9 roadmap scenarios), Playwright E2E
  workflows, and CI-failure diagnosis (e.g. the reversal read-after-commit
  race fixed in `f816af7`).
- **Frontend UI implementation** — first build against assumed contracts
  (later replaced by the real API), mock-data removal during integration,
  and the final “Dhaka Ledger” design alignment of all five pages.
- **Documentation assistance** — this file, `DECISIONS.md`, `README.md`, and
  the audit/supporting docs, drafted from verified source state.

## Mistakes and verification

AI-generated mistakes did occur and were caught by execution, not by
inspection alone. The verified incidents — per-line discount rounding,
the concurrent-reversal race, branch-code contract drift, frontend/backend
DTO drift, a self-inflicted invalid date format in a new test, and
duplicate-accessible-name/feedback collisions in the UI — are recorded
chronologically in `notes/ai-mistakes.md` with detection and fixes.

Every milestone was verified by running the relevant suites: `dotnet build`,
backend unit + live integration tests (environment-gated; counts checked,
since unset env vars make integration tests no-ops), frontend
`tsc`/ESLint/Vitest/production build, Docker health checks, and Playwright
E2E against the real stack. The final full-project audit (December 2026,
commit `8fb3330`) re-verified the whole repository read-only: backend
148 unit + 53 live integration tests, frontend 19 unit tests, E2E 28/28 —
recorded as a point-in-time snapshot in `README.md`, not a guarantee.

**Lessons carried forward**

- Backend DTOs/controllers are the contract source of truth; frontend types
  drift silently unless re-checked against them (§21/§26 alignment work).
- Concurrency bugs hide behind sequential/unit tests; post-lock re-reads and
  live-PostgreSQL races are required to surface them.
- Money allocation must start from the rounded total (largest remainder),
  not per-line rounding, or line items stop summing to the total.
- Environment-gated tests can “pass” without running — always confirm the
  reported test count matches the suite size.
- Playwright strict mode is a useful tripwire for duplicate accessible
  names and duplicated user feedback.

## Human role and limitations

The human authored the task specifications (including `AGENTS.md`), reviewed
intermediate reports, and directed each phase; final review and deployment
decisions remain the human's responsibility. Known limitations: no
authentication/authorization is implemented (see `DECISIONS.md` §10 and
“Production Improvements”); the frontend admission fee preview is
non-authoritative (server totals always win); committed configuration
contains development-only placeholder credentials matching
`.env.example`.
