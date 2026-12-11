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
curl http://localhost:8080/health   # expect HTTP 200 once the API is ready
```

The API listens on `http://0.0.0.0:8080` inside its container and is published on the host as `127.0.0.1:8080:8080` (loopback only), so from the host it is always at `http://localhost:8080`. PostgreSQL and Redis are reached by the API over the internal Compose network (`postgres:5432`, `redis:6379`); in this development stack their host ports are additionally bound to `127.0.0.1` only for local tools/tests — never `0.0.0.0` — and in `docker-compose.prod.yml` they publish no host ports at all. The API service healthcheck probes `http://localhost:8080/health` from inside the container.

The development Compose stack runs EF migrations automatically at API startup (`DATABASE_AUTO_MIGRATE=true` by default), so a fresh clone works as-is; set it to `false` to manage migrations manually with `dotnet ef database update` (see `DECISIONS.md`).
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
| `ASPNETCORE_URLS` | Listen URLs | Optional | Compose/Dockerfile: `http://0.0.0.0:8080`; `dotnet run` uses launchSettings (`http://localhost:8080`) | No |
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
| `REDIS_PORT` | Host-published Redis port (dev only, loopback-bound) | Optional | `6379` | No |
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

Live integration tests need real PostgreSQL (and Redis for the cache suite). They are **environment-gated**: without the variables below they report as passed without touching a database — `dotnet test` alone does not run them against a database. There is no Testcontainers setup; CI provides service containers. The runner creates a **uniquely named disposable database per run** on that server (the `Database` value in the variable is only a name prefix and need not exist) and drops it at process exit, so stale test data never accumulates — in particular the 3-digit branch-code space cannot be exhausted by earlier runs.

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

Base prefix `/api` — every route is also available **without** the prefix (assignment-compatible aliases, e.g. `POST /payments`, `GET /students/{id}`, `POST /payments/{id}/reversal`; the frontend uses the `/api` forms). Errors are RFC 7807 ProblemDetails: 400 validation, 404 not found, 409 conflict/duplicate, 422 business rule. Money fields are whole-Taka integers.

| Area | Endpoints |
| --- | --- |
| Branches | `POST /api/branches` · `GET /api/branches?page=&pageSize=` · `GET /api/branches/{id}` · `GET /api/branches/{branchId}/dues` (outstanding dues by program) |
| Programs & courses | `POST /api/programs` (body includes `courses: [{name, fee}]`, created atomically) · `GET /api/programs?page=&pageSize=` (courses embedded) · `GET /api/programs/{id}` · `POST /api/courses` · `GET /api/courses?programId=&page=&pageSize=` · `GET /api/courses/{id}` · `PATCH /api/courses/{id}` (`{fee}`, current fee only) |
| Admission | `POST /api/students` (canonical; response includes branch, program, snapshotted courses, `initialDueAmount`) · `POST /api/admissions` (retained alias, same service) |
| Students | `GET /api/students?branchId=&programId=&search=&page=&pageSize=` (list projection incl. `totalPaid`/`due`; page params validated, not clamped) · `GET /api/students/{id}` (snapshots, balances, payment history) |
| Payments | `POST /api/payments` (201 new / 200 idempotent replay; `Idempotency-Key` header or body `idempotencyKey` optional — when neither is supplied the server generates a one-off key and the payment is simply not replayable) · `POST /api/students/{studentId}/payments` (nested alias; student id from route, cashier branch in body) · body field `receivedAt` (alias `receivedAtUtc`) accepts any offset, is converted to UTC, future times are rejected (400, field `receivedAt`); responses carry both `receivedAt` and `receivedAtUtc` · `GET /api/payments?studentId=` (400 if missing) · `GET /api/payments/{id}` |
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
receipts, serials 1–2146 with 0 missing, branch counter at 2146. Workload distribution (both runs): **one branch, 100 prepared students, one student pinned per VU** (round-robin over the prepared IDs), payment amount 100 — so all 100 VUs contend on the single branch’s receipt counter, by design measuring the gapless-allocation path.
Post-tuning rerun (December 2026, identical workload under `max_connections=200` / API pool 50): **2,035 successful, 0 failed, 32.5 req/s, median 2.77 s, p95 5.52 s**, receipt-gap check **PASS** (2,035 distinct serials 1–2035). This is comparable to the pre-tuning run within run-to-run variance; **no performance improvement is claimed** — the bottleneck remains the intentional per-branch counter serialization, and the pool change’s purpose was preventing connection exhaustion, not raising throughput.Operational
note from the same run: afterwards PostgreSQL reported “too many clients”
(default `max_connections=100` vs. the API’s Npgsql pool) until the API
container was restarted to release its pool — raise both limits before larger
runs.

## Production deployment

> **Authentication is out of scope for this assignment and is not implemented.**
> There are no user accounts, logins, roles, or per-operator audit identities
> in this application. Anyone who can reach the API can create branches,
> admit students, collect and reverse payments, and read student data.
> **For a real multi-user production deployment, add authentication/RBAC before public exposure. Until then, do not expose this API to the public internet for multi-user use.
> authentication/RBAC is added.** The setup below suits a trusted network /
> single-operator deployment behind your own proxy; the reverse-proxy and
> secrets hardening here does not change that.

### Server requirements

- A Linux host (or VM) with Docker Engine + Compose v2, enough capacity for
  the PostgreSQL/Redis/API containers, and outbound access for image pulls.
- A DNS name (e.g. `api.your-domain.example`) resolving to the host, with
  ports **80 and 443** reachable for the reverse proxy’s TLS certificates.
  PostgreSQL (5432) and Redis (6379) must **never** be reachable from outside
  the host — in `docker-compose.prod.yml` they publish no host ports at all,
  and the API port is bound to `127.0.0.1` for the same-host proxy.
- A same-host reverse proxy terminating HTTPS: **Caddy** (automatic HTTPS) or
  **nginx + certbot**. This task does not configure your server for you; the
  examples below assume Caddy on the same host.

### Required environment variables (production)

Copy the template on the server and fill it in (never commit the filled file):

```bash
cp .env.production.example .env.production
# generate secrets, e.g.:  openssl rand -hex 24
```

| Variable | Required | Secret | Purpose |
| --- | --- | --- | --- |
| `POSTGRES_PASSWORD` | Yes (Compose fails fast otherwise) | **Yes** | PostgreSQL password |
| `REDIS_PASSWORD` | Yes | **Yes** | Redis password |
| `CORS_ALLOWED_ORIGINS` | Yes — the API refuses to start in Production without it | No | Exact frontend origin(s), comma-separated, no trailing slash |
| `POSTGRES_DB` / `POSTGRES_USER` | Yes | No | Database name / user |
| `TRUSTED_PROXY_IPS` | Recommended | No | Proxy IP(s) whose `X-Forwarded-*` headers are trusted (`127.0.0.1` for same-host) |

Fixed in `docker-compose.prod.yml`: `ASPNETCORE_ENVIRONMENT=Production`,
`Database__AutoMigrate=true` (EF migrations run at API startup, serialized by
a PostgreSQL advisory lock; existing data in the volume is preserved),
`max_connections=200`, API pool `Maximum Pool Size=50`, named volumes
`postgres-prod-data` / `redis-prod-data`. Swagger/OpenAPI are disabled in
Production. Note: `AllowedHosts` is `*` in the shipped appsettings — the reverse proxy must validate the `Host` header (or tighten `AllowedHosts` for your deployment).

### Deployment steps

```bash
# 1) On the server: clone at the intended commit and enter the repo
git clone https://github.com/tausifahamedsabab/student-fee-ledger.git
cd student-fee-ledger
git checkout <release-commit-or-tag>

# 2) Create .env.production from the template and fill in real secrets,
#    your frontend origin, and TRUSTED_PROXY_IPS (see table above).

# 3) BACK UP FIRST if a production database already exists (see Backup below).

# 4) Build and start (migrations run automatically on first start):
docker compose --env-file .env.production -f docker-compose.prod.yml up -d --build

# 5) Verify (from the server, then via the public HTTPS name):
curl -fsS http://127.0.0.1:8080/health
curl -fsS https://api.your-domain.example/health/ready
curl -s -o /dev/null -w '%{http_code}\n' https://api.your-domain.example/swagger/index.html   # expect 404
# CORS: allowed origin gets Access-Control-Allow-Origin, others do not:
curl -s -i -X OPTIONS -H 'Origin: https://your-frontend-domain.example' \
  -H 'Access-Control-Request-Method: GET' https://api.your-domain.example/api/branches | grep -i access-control-allow-origin
# Data services must be unreachable from outside the host, e.g.:
ss -ltnp | grep -E ':(5432|6379)'   # expect: nothing listening
```

Reverse proxy examples (same host):

```text
# Caddy (/etc/caddy/Caddyfile) — automatic HTTPS:
api.your-domain.example {
    reverse_proxy 127.0.0.1:8080
}
```

```nginx
# nginx (with certbot-managed certificates for api.your-domain.example):
server {
    listen 443 ssl;
    server_name api.your-domain.example;
    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

Frontend: deploy `frontend/` to any static host (Vercel config is included:
root directory `frontend/`, `npm run build`, SPA rewrite). Set
`VITE_API_BASE_URL=https://api.your-domain.example` at **build time** and set
the backend’s `CORS_ALLOWED_ORIGINS` to that frontend’s exact origin.

Updating: take a backup (below), `git pull` (or checkout the new release),
re-run step 4, verify health. Rolling back application code is
`git checkout <previous-release>` + step 4; database rollback requires
restoring the pre-deploy backup if a migration ever changed.

### Backup and restore

Take a backup **before the first production start over existing data and
before every update**. PostgreSQL is the only stateful service that matters
(Redis is cache-only with AOF; losing it only causes cache misses):

```bash
# Initial/manual backup (custom format, timestamped):
docker compose --env-file .env.production -f docker-compose.prod.yml exec -T postgres \
  pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc > "backup-$(date +%F-%H%M).dump"

# Restore into the running database (destroys current contents — be sure):
docker compose --env-file .env.production -f docker-compose.prod.yml exec -T postgres \
  pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists < backup-YYYY-MM-DD-HHMM.dump
```

Schedule the `pg_dump` via cron/systemd timer and copy dumps off-host.
**Test a restore before you need it** (restore into a scratch database and
boot the stack against it). Never use `docker compose down -v` in production:
it deletes the `postgres-prod-data` volume.

### Troubleshooting (production)

| Symptom | Check |
| --- | --- |
| API exits immediately with a CORS message | `CORS_ALLOWED_ORIGINS` (or `Cors__AllowedOrigins`) unset — Production refuses localhost fallback by design |
| Compose interpolation errors | A required variable in `.env.production` is missing/empty (`:?` guards fail fast) |
| `/health/ready` 503 | `docker compose --env-file .env.production -f docker-compose.prod.yml logs api postgres redis`; check DB/Redis reachability and credentials |
| Browser CORS errors | Origin must match exactly (scheme+host+port); the value is read at API startup — restart the API after changing it |
| HTTPS redirects loop behind proxy | Set `TRUSTED_PROXY_IPS` to the proxy IP so `X-Forwarded-Proto` is honored |
## Verification status

Latest verified snapshot (December 2026, branch-dues + load-test milestone): backend build 0 errors; backend unit tests 151 passed; live PostgreSQL/Redis integration tests 55 passed; frontend unit tests 21 passed; frontend lint and production build passed; Playwright E2E 30 passed. These are point-in-time results, not guarantees for future changes. The concurrency tests assert correctness invariants (gapless receipts, exact success/failure counts). A measured k6 baseline now exists — see “k6 Load Test” below — but it is a single-host Docker measurement, not a production capacity claim.

## Project rules & further reading

- `AGENTS.md` — binding project rules (money as `long`, AwayFromZero rounding, transactional receipt counter, PostgreSQL-owned concurrency, UTC/`timestamptz` storage with Asia/Dhaka business days, immutable payments, RFC 7807 errors).
- `DECISIONS.md` — architectural and business decisions with rationale, plus planned production improvements.
- `AI_USAGE.md` / `notes/ai-mistakes.md` — how AI tooling was used and verified, including mistakes caught during development.
- `frontend/README.md` — frontend-specific notes.
