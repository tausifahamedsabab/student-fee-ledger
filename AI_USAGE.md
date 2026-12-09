# AI usage record

This project was built with AI assistance (Muse Spark via OpenCode),
directed task‑by‑task by a human using a series of written specifications.
This file records what the AI did, how it was verified, and its limits.

## What the AI implemented

1. **Frontend foundation** — React 18/TypeScript/Vite/Tailwind dashboard
   (Setup, Admission, Students, StudentDetails, DailyCollection pages;
   reusable components; `BranchContext`; API client/types/error mapping;
   integer‑Taka money and Asia/Dhaka time utilities). Initially built
   against mock data because no backend endpoints existed yet, with the
   assumed contract documented in code.
2. **Backend domain foundation** — Domain entities, `FeeCalculator`
   (AwayFromZero decimal discount rounding), `DhakaDay`, Application
   repository/UoW/payment‑service abstractions, EF Core configurations +
   `LedgerDbContext` (including the payment‑immutability guard),
   transactional receipt‑number allocator (`UPDATE … RETURNING`), the
   `InitialCreate` migration, and unit + live‑PostgreSQL integration tests.
3. **Docker infrastructure** — root `docker-compose.yml` (PostgreSQL 17,
   Redis 7 with AOF, API waiting on healthchecks), multi‑stage .NET 10
   `backend/Ledger.Api/Dockerfile` (moved there in B10), root `.env.example`, `.dockerignore`.
4. **Backend REST API** — Application services for branches, courses,
   admissions, students, enrollments, payments/reversals and the daily
   collection report; thin controllers with DTOs; RFC 7807 error mapping
   (400/404/409/422); API integration tests and design decisions in
   `DECISIONS.md`.
5. **Frontend–backend integration** — frontend types/services rewritten to
   the real backend contracts, mock data deleted, all pages wired to live
   endpoints (including payment collection/reversal), CORS added to the
   API, Vitest unit tests for frontend utilities.
6. **Final audit & production‑readiness pass** — requirements/security
   review, dead‑scaffolding removal (template WeatherForecast endpoint,
   unused frontend assets/services/exports), localhost‑only port binding,
   placeholder‑credential alignment, concurrent‑reversal and
   credit‑balance tests, full verification, and the commit/push.
7. **Production deployment & CI/CD** — health endpoints
   (`/health/live`, `/health/ready`), environment‑only credentials,
   opt‑in startup migrations, explicit CORS origin env var,
   `docker-compose.prod.yml`, Vercel configuration for the frontend
   (SPA rewrite, build‑time API URL), and a GitHub Actions workflow
   (backend build/tests with a PostgreSQL service, frontend
   lint/test/build, Compose validation, API image build). Verified by
   running the production Compose stack with a fresh database
   (auto‑migration, health, CORS allow/deny all observed live) — no
   cloud deployment was performed or automated.
8. **Playwright end‑to‑end browser tests** — Chromium (desktop + mobile)
   journeys against the real Docker stack covering navigation, setup,
   admission, payment/reversal, daily collection, validation/empty
   states, duplicate-submit prevention and responsive drawer; fixed two
   real bugs found by the suite (page unmount on branch reload eating
   success feedback; branch list truncation at 100). Wired into CI with
   failure screenshot/trace artifacts. Verified locally: 24/24 browser
   tests pass (12 workflows × 2 projects).
9. **Required‑schema alignment** — the final mandated database design
   (programs/student_courses snapshots replacing enrollments,
   `CHAR(3)` branch codes, `CHAR(10)` receipt numbers, idempotency keys,
   lock‑protected due validation) was implemented across Domain,
   Application, EF configurations/migration, REST API and frontend,
   with the pre‑production migration baseline replaced after confirming
   dev databases held only generated test data. Verified with 89 unit
   tests, 18 live‑PostgreSQL integration tests (concurrent payments,
   idempotent replays, duplicate reversals, due limits), and curl
   workflows on both dev and production Compose stacks.

## How the work was verified

Every claim above was checked by execution, not just inspection:
`dotnet build`, backend unit tests and live‑PostgreSQL integration tests
(run against Docker PostgreSQL, including concurrency tests for receipt
allocation and reversals), frontend `tsc` strict build, ESLint, Vitest,
production Vite build, `docker compose config/build/up` with healthchecks,
applying the EF migration to the Docker database, and curl‑driven
end‑to‑end workflows against the containerized API mirroring the UI
payloads. Failures found during verification (e.g. duplicate route names,
record validation attributes, a missing CORS policy) were fixed and
re‑verified rather than skipped.

## Human role

The human authored the task specifications (including the project rules in
`AGENTS.md`), reviewed intermediate reports, asked verification questions
(e.g. whether earlier milestones were complete), and directed each next
phase. Final code review and any deployment decisions remain the human's
responsibility.

## Known limitations (honest record)

- No automated browser click‑through test was performed; UI workflows were
  verified at the API level with the same payloads the UI sends, plus the
  dev/production servers serving the app.
- No authentication/authorization was implemented — it was not required by
  the assignment; do not expose this API beyond localhost without adding it.
- Committed configuration contains development‑only placeholder credentials
  (matching `.env.example`); real deployments must supply secrets via the
  environment.
- The frontend admission screen shows a clearly labelled fee *preview*
  before submission; authoritative totals always come from the server.
- Some work happened in parallel sessions against the same working tree
  (e.g. the backend domain foundation appeared while the frontend was
  being built); the audit reconciled both against `AGENTS.md`.
