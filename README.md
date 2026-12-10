# Student Fee Ledger

Student Fee Ledger is a multi-branch fee-collection system for training institutes in Bangladesh: admissions with snapshotted course fees and discounts, immutable payments with gapless per-branch receipts, full reversals, and daily collection reporting by Asia/Dhaka business day.
It pairs a .NET 10 API (EF Core + PostgreSQL + Redis cache) with a React 18 + TypeScript frontend; all money is whole Taka (`long`/`bigint`) and the server is the only authority for fees, discounts, balances, and receipt numbers.

## Features (implemented)

- **Setup** — branches (exactly 3 numeric code digits, forms the receipt prefix), programs created atomically with their courses, course creation, and course current-fee updates via `PATCH` (admission snapshots are never altered).
- **Admission** — student + program + selected courses with a server-computed discount (0–100%, ≤2 decimal places, `AwayFromZero` rounding, largest-remainder allocation); per-course fee/discount/payable snapshots are stored at admission.
- **Students** — server-side search (name/mobile), branch/program filters, database paging; list rows carry server-computed `totalPaid`/`due`; details show snapshots, balances, and payment history.
- **Payments & reversals** — payments are validated against the calculated due under a student-row lock, issued gapless receipt numbers from a transactional per-branch counter, and are idempotent by key (replays return the original record; a reused key with a different payload is a 409). Reversals are full-only corrections in a separate immutable record; original payments are never updated or deleted.
- **Daily collection** — gross received, reversed-made, and net amounts per branch per Dhaka business day, with separate payments and reversals lists.
- **Branch dues report** — outstanding student balances for a branch, aggregated by program in SQL (see “Branch Due Report” below).
- **Persistence & cache** — PostgreSQL is the source of truth for all financial data; Redis caches only the branch and program lists (5-minute default TTL, silently falling back to PostgreSQL).

## Technology stack

| Layer | Technology |
| --- | --- |
| Backend | .NET 10 (`net10.0`), ASP.NET Core Web API, EF Core 10.0.0 + Npgsql 10.0.0, FluentValidation 12.2.0, Swashbuckle 10.0.0 (Development only) |
| Database / cache | PostgreSQL 16 (dev Compose) / 17 (prod Compose), Redis 7 (StackExchange.Redis 3.5.0) |
| Frontend | React 18.3.1, TypeScript (strict), Vite 8, Tailwind CSS 4, React Router 7, Vitest |
| Tests | xUnit (backend unit + live-PostgreSQL integration), Playwright (browser E2E) |
| Infrastructure | Docker Compose (dev + prod files), GitHub Actions CI |

## Prerequisites

- Docker Engine with Compose v2 (for the Docker path below), **or**
- .NET 10 SDK (to build/run the backend and apply EF migrations without Docker) and Node.js + npm (frontend; see `frontend/package.json`).

## Run locally

### Option A — Docker (recommended)

```bash
cp .env.example .env       # development-only placeholder credentials; never commit a filled .env
docker compose up -d --build
```

The API container does **not** migrate by default (`DATABASE_AUTO_MIGRATE=false`), so on a fresh database apply migrations once (requires the .NET SDK; targets the Compose PostgreSQL published on `localhost:5432`):

```bash
# PowerShell — use your .env values
$env:LEDGER_CONNECTION_STRING = "Host=localhost;Port=5432;Database=ledger;Username=ledger;Password=ledger"
dotnet ef database update --project backend/src/Ledger.Infrastructure --startup-project backend/src/Ledger.Infrastructure
```

…or restart with migrations enabled: `DATABASE_AUTO_MIGRATE=true docker compose up -d api`.

Then verify: `curl http://localhost:8080/health` → `Healthy`. Stop with `docker compose down` (keeps the `pgdata`/`redis-data` volumes). **Never** use `down -v` unless you intend to delete all local data.

### Option B — backend on the host

```bash
cd backend
dotnet run --project src/Ledger.Api/Ledger.Api.csproj   # http://localhost:8080 (launchSettings "http" profile)
```

The API reads its connection strings **only from the environment** (see below); without them it still starts, but database-backed endpoints cannot serve data. With `ASPNETCORE_ENVIRONMENT=Development` (the default launch profile), Swagger UI is at `http://localhost:8080/swagger`.

### Frontend

```bash
cd frontend
npm install
cp .env.example .env.local   # VITE_API_BASE_URL=http://localhost:8080 (the client appends /api if missing)
npm run dev                  # http://localhost:5173
```

On first run (no branches exist) every page shows a “No branches yet” empty state directing you to **Setup** to create the first branch. The selected branch persists in `localStorage`.

## Environment variables

### Backend (API process)

| Variable | Purpose | Required? | Default / fallback | Secret |
| --- | --- | --- | --- | --- |
| `ConnectionStrings__Postgres` | PostgreSQL connection string (preferred key) | Required for DB endpoints | Falls back to `ConnectionStrings__DefaultConnection`; if neither is set the DbContext is not registered | Yes |
| `ConnectionStrings__DefaultConnection` | Legacy PostgreSQL connection string | Alternative to above | — | Yes |
| `Redis__ConnectionString` | Redis connection string (preferred key) | Optional | Falls back to `ConnectionStrings__Redis`; if unset, caching is a no-op and PostgreSQL serves reads | Yes (if it contains a password) |
| `ConnectionStrings__Redis` | Legacy Redis connection string | Alternative to above | — | Yes (if it contains a password) |
| `Cache__DefaultTtlMinutes` | Cache TTL for branch/program lists | Optional | `5`; invalid or ≤0 values also fall back to 5 | No |
| Cache__Namespace | Cache key namespace prefix (isolates environments sharing one Redis, e.g. integration tests vs app) | Optional | Derived deterministically from the PostgreSQL connection string (db<hash>:); default: when neither is set | No |
| `Database__AutoMigrate` | Apply EF migrations at startup | Optional | `false` (prod Compose sets `true`) | No |
| `Cors__AllowedOrigins` | Comma-separated browser origins (highest precedence) | Optional | See `CORS_ALLOWED_ORIGINS`, then `Cors:AllowedOrigins` in appsettings (localhost Vite origins) | No |
| `CORS_ALLOWED_ORIGINS` | Comma-separated browser origins (deployment interop name) | Optional | See above | No |
| `ASPNETCORE_ENVIRONMENT` | Environment name; Swagger/OpenAPI only in `Development` | Optional | Compose dev: `Development`; prod: `Production` | No |
| `ASPNETCORE_URLS` | Listen URLs | Optional | Compose/Dockerfile: `http://+:8080`; `dotnet run` uses launchSettings (`http://localhost:8080`) | No |
| `LEDGER_CONNECTION_STRING` | EF Core tools only (`dotnet ef …`) | Required only to apply migrations | Design-time placeholder without credentials (migration generation works offline) | Yes |

### Frontend (Vite, build-time)

| Variable | Purpose | Required? | Default / fallback | Secret |
| --- | --- | --- | --- | --- |
| `VITE_API_BASE_URL` | Backend origin, e.g. `http://localhost:8080` or `https://api.example.com/api` (a missing `/api` suffix is appended) | Required in production deployments | Dev builds: `http://localhost:8080/api`; production builds: relative `/api` | No (baked into the bundle) |

### Docker / Compose (root `.env`, see `.env.example`)

| Variable | Purpose | Required? | Default | Secret |
| --- | --- | --- | --- | --- |
| `POSTGRES_DB`, `POSTGRES_USER` | Database name/user | Prod Compose: **required** | `ledger` (dev) | No |
| `POSTGRES_PASSWORD` | PostgreSQL password | Prod Compose: **required** | `ledger` (dev placeholder) | **Yes** |
| `POSTGRES_PORT` | Host-published PostgreSQL port (dev only) | Optional | `5432` | No |
| `REDIS_PASSWORD` | Redis password | Prod Compose: **required** | `change-me-dev-only` (dev placeholder) | **Yes** |
| `REDIS_PORT` | Host-published Redis port (dev only) | Optional | `6379` | No |
| `API_PORT` | Host-published API port | Optional | `8080` | No |
| `ASPNETCORE_ENVIRONMENT` | API environment in Compose | Optional | `Development` (dev file) | No |
| `DATABASE_AUTO_MIGRATE` | Startup migrations in dev Compose | Optional | `false` | No |

### Tests only

| Variable | Purpose | Required? | Default | Secret |
| --- | --- | --- | --- | --- |
| `LEDGER_TEST_CONNECTION_STRING` | PostgreSQL for integration tests (use a disposable database) | Required to actually run DB integration tests | Unset ⇒ integration tests are no-ops | Yes |
| `LEDGER_TEST_REDIS_CONNECTION_STRING` | Redis for cache integration tests | Required for Redis-gated tests | Unset ⇒ those tests are no-ops | Yes |

## Testing

Backend:

```bash
dotnet build backend/Ledger.sln
dotnet test backend/tests/Ledger.UnitTests/Ledger.UnitTests.csproj
```

Live integration tests need real PostgreSQL (and Redis for the cache suite). They are **environment-gated**: without the variables below they report as passed without touching a database — `dotnet test` alone does not run them against a database. There is no Testcontainers setup; CI provides service containers.

```bash
docker compose up -d postgres redis
# PowerShell:
$env:LEDGER_TEST_CONNECTION_STRING = "Host=localhost;Port=5432;Database=student_fee_ledger_test;Username=ledger;Password=ledger"
$env:LEDGER_TEST_REDIS_CONNECTION_STRING = "localhost:6379,password=change-me-dev-only,abortConnect=false"
dotnet test backend/tests/Ledger.IntegrationTests/Ledger.IntegrationTests.csproj
```

Frontend (from `frontend/`):

```bash
npm test          # Vitest unit tests
npm run lint      # ESLint
npm run build     # TypeScript (tsc -b) + production Vite build
```

Browser E2E (Playwright, real Docker stack, no mocked API):

```bash
docker compose up -d --build     # from the repository root
npm run test:e2e:install         # once: download Chromium
cd frontend && npm run test:e2e  # Playwright starts the Vite dev server itself
```

## API overview

Base prefix `/api`. Errors are RFC 7807 ProblemDetails: 400 validation, 404 not found, 409 conflict/duplicate, 422 business rule. Money fields are whole-Taka integers.

| Area | Endpoints |
| --- | --- |
| Branches | `POST /api/branches` · `GET /api/branches?page=&pageSize=` · `GET /api/branches/{id}` · `GET /api/branches/{branchId}/dues` (outstanding dues by program) |
| Programs & courses | `POST /api/programs` (body includes `courses: [{name, fee}]`, created atomically) · `GET /api/programs?page=&pageSize=` (courses embedded) · `GET /api/programs/{id}` · `POST /api/courses` · `GET /api/courses?programId=&page=&pageSize=` · `GET /api/courses/{id}` · `PATCH /api/courses/{id}` (`{fee}`, current fee only) |
| Admission | `POST /api/students` (canonical; response includes branch, program, snapshotted courses, `initialDueAmount`) · `POST /api/admissions` (retained alias, same service) |
| Students | `GET /api/students?branchId=&programId=&search=&page=&pageSize=` (list projection incl. `totalPaid`/`due`; page params validated, not clamped) · `GET /api/students/{id}` (snapshots, balances, payment history) |
| Payments | `POST /api/payments` (201 new / 200 idempotent replay; body `idempotencyKey` also sent as `Idempotency-Key` header) · `GET /api/payments?studentId=` (400 if missing) · `GET /api/payments/{id}` |
| Reversals | `POST /api/payments/{id}/reversal` (canonical; `Idempotency-Key` header UUID preferred, body field fallback) · `POST /api/payments/{id}/reversals` (retained alias) |
| Daily collection | `GET /api/branches/{branchId}/collections?date=YYYY-MM-DD` (canonical) · `GET /api/reports/daily-collection?branchId=&date=` (retained alias, identical data). `date` is an Asia/Dhaka business day; the response carries gross `totalCollectedAmount`, `totalReversedAmount` (by `reversed_at`, original payment's branch), `netAmount`, `receiptCount`, plus `payments` and `reversals` lists (legacy `postedCount`/`reversedAmount` fields retained) |
| Health | `GET /health` and `GET /health/ready` (PostgreSQL + Redis checks) · `GET /health/live` (process only) |

Swagger UI and the OpenAPI document are exposed **only** when `ASPNETCORE_ENVIRONMENT=Development`.

Key rules (see `DECISIONS.md` for rationale): receipt numbers are `<3-digit branch code><7-digit per-branch sequence>` allocated transactionally (gapless; no PostgreSQL sequences); due is calculated (`totalPayable − Σ non-reversed payments`), never stored; payments are immutable — corrections are full reversals only.

## Branch Due Report

`GET /api/branches/{branchId}/dues` returns the outstanding balances of the
branch’s admitted students, aggregated **in PostgreSQL** by program. Per-student
due uses exactly the student-details formula
(`totalPayable − Σ non-reversed payments`); only students with a **positive**
due contribute to `studentCount` and amounts, so fully-paid students count as
0/0 and reversed payments restore the due. Programs appear when they have at
least one admitted student in the branch, including 0/0 rows. Unknown branch
→ 404. The endpoint is read-only and never cached.

```bash
curl http://localhost:8080/api/branches/<branchId>/dues
```

Example response (illustrative values, actual DTO shape):

```json
{
  "branchId": "3f2504e0-4f89-41d3-9a0c-0305e82c3301",
  "branchName": "Dhanmondi",
  "branchCode": "101",
  "totalDueAmount": 13000,
  "studentCount": 2,
  "programs": [
    { "programId": "…", "programName": "Web Development", "studentCount": 1, "totalDueAmount": 6000 },
    { "programId": "…", "programName": "Graphic Design", "studentCount": 1, "totalDueAmount": 7000 }
  ]
}
```

The frontend **Branch Dues** page (sidebar, and a tab beside Daily Collection)
renders exactly these server values for the currently selected branch.

## k6 Load Test

`loadtest/payments.js` drives the real `POST /api/payments` endpoint with a
constant **100 VUs for 60 seconds**. It is guarded so it cannot run
accidentally against the wrong target: it requires a dedicated test API base
URL, test branch ID, prepared student IDs, a unique run ID, and
`LOADTEST_CONFIRM_ISOLATED=true`, and it rejects production-looking URLs.
There is no authentication in the application, so no token is used. Generated
output goes to the git-ignored `loadtest/results/`.

Prerequisites: k6 installed natively (see <https://k6.io/docs/getting-started/installation/>)
**or** Docker (the measured run below used the `grafana/k6` image, k6 v2.4.0).
Never run it against production or a database with real student/payment data.

```powershell
# 1) Start the dev stack and prepare dedicated test data (branch + program +
#    100 students with large payables). Preparation never deletes anything.
docker compose up -d --build
.\loadtest\prepare.ps1 -ApiBaseUrl http://localhost:8080/api

# 2) Set the environment variables printed by prepare.ps1, e.g.:
$env:LOADTEST_API_BASE_URL = 'http://localhost:8080/api'
$env:LOADTEST_BRANCH_ID = '<branchId from prepare output>'
$env:LOADTEST_STUDENT_IDS = '<comma-separated ids from prepare output>'
$env:LOADTEST_RUN_ID = '<runId from prepare output>'
$env:LOADTEST_CONFIRM_ISOLATED = 'true'

# 3a) Native k6:
k6 run --summary-export loadtest/results/summary.json loadtest/payments.js

# 3b) …or the Docker image (same script/env; API reached over the Compose network):
docker run --rm --network student-fee-ledger_default -v "${PWD}\loadtest:/loadtest" -w /loadtest `
  -e LOADTEST_API_BASE_URL=http://sfl-api:8080 -e LOADTEST_BRANCH_ID=$env:LOADTEST_BRANCH_ID `
  -e "LOADTEST_STUDENT_IDS=$env:LOADTEST_STUDENT_IDS" -e LOADTEST_RUN_ID=$env:LOADTEST_RUN_ID `
  -e LOADTEST_CONFIRM_ISOLATED=true `
  grafana/k6 run --summary-export /loadtest/results/summary.json payments.js

# 4) Verify receipt numbering for exactly this run (SQL correlation via the
#    k6-<RUN_ID>- idempotency-key prefix; compares against k6 successes):
.\loadtest\verify-receipts.ps1 -RunId $env:LOADTEST_RUN_ID -BranchId $env:LOADTEST_BRANCH_ID `
  -SummaryJson .\loadtest\results\summary.json
```

Interpreting results: `successful_payments` is the custom counter of HTTP 201
responses; `business_rule_errors` / `infrastructure_errors` split ProblemDetails
422s from transport/5xx failures. Thresholds are smoke bounds for a local
single-host stack (`http_req_failed` rate < 5%, p95 < 2000 ms), not production
SLOs — a crossed threshold is a finding to report, not to tune away silently.
Because the workload is closed-loop (100 VUs always in flight), latency
includes queueing behind the per-branch receipt counter and student-row locks.

**Measured baseline (December 2026, actual run — not a guarantee):** Windows
host, Docker dev stack, k6 v2.4.0 Docker image, dedicated branch `871`
(“k6 Load Test Branch”, dev database, generated test data only), 100 prepared
students (payable 100,000,000 each, payment amount 100). Results: **2,146
successful payments, 0 failed** (4,292/4,292 checks passed), **34.3 req/s**,
median 2.85 s, **p95 7.23 s** — the `p(95)<2000` threshold was **crossed**
(process exit non-zero) while the failure-rate threshold passed. Receipt-gap
verification: **PASS** — 2,146 run payments = 2,146 k6 successes, 2,146 distinct
receipts, serials 1–2146 with 0 missing, branch counter at 2146. Operational
note from the same run: afterwards PostgreSQL reported “too many clients”
(default `max_connections=100` vs. the API’s Npgsql pool) until the API
container was restarted to release its pool — raise both limits before larger
runs.

## Docker & deployment notes

- **Development** (`docker-compose.yml`): PostgreSQL 16 (`pgdata` volume), Redis 7 with AOF (`redis-data`), API built from the repository root context via `backend/Ledger.Api/Dockerfile` (multi-stage .NET 10, non-root `app` user, exposes 8080). The API waits for healthy PostgreSQL/Redis, connects using Compose service names (not `localhost`), and publishes the PostgreSQL, Redis, and API ports on `127.0.0.1` only. PostgreSQL runs with `max_connections=200` and the API pool is capped at `Maximum Pool Size=50` (see DECISIONS §41 for the sizing rule). Migrations are off by default.
- **Production** (`docker-compose.prod.yml`): self-contained PostgreSQL 17 + Redis + API; all secrets and `CORS_ALLOWED_ORIGINS` are **required** environment variables (Compose fails fast when unset); only the API port is published (put TLS in front of it); `Database__AutoMigrate=true`. Managed-service alternative: run the same Dockerfile on any Docker host with `ConnectionStrings__Postgres` / `Redis__ConnectionString` pointing at managed instances.
- **Authentication/authorization is not implemented.** Do not expose this API beyond a trusted network until it is added; requiring secrets in Compose is not a security boundary. See “Production Improvements” in `DECISIONS.md`.
- Frontend deployment (e.g. Vercel, root directory `frontend/`, see `frontend/vercel.json`): set `VITE_API_BASE_URL` to the deployed API origin at build time and allow the frontend origin in the backend’s CORS configuration.

## Verification status

Latest verified snapshot (December 2026, branch-dues + load-test milestone): backend build 0 errors; backend unit tests 151 passed; live PostgreSQL/Redis integration tests 55 passed; frontend unit tests 21 passed; frontend lint and production build passed; Playwright E2E 30 passed. These are point-in-time results, not guarantees for future changes. The concurrency tests assert correctness invariants (gapless receipts, exact success/failure counts). A measured k6 baseline now exists — see “k6 Load Test” below — but it is a single-host Docker measurement, not a production capacity claim.

## Project rules & further reading

- `AGENTS.md` — binding project rules (money as `long`, AwayFromZero rounding, transactional receipt counter, PostgreSQL-owned concurrency, UTC/`timestamptz` storage with Asia/Dhaka business days, immutable payments, RFC 7807 errors).
- `DECISIONS.md` — architectural and business decisions with rationale, plus planned production improvements.
- `AI_USAGE.md` / `notes/ai-mistakes.md` — how AI tooling was used and verified, including mistakes caught during development.
- `frontend/README.md` — frontend-specific notes.
