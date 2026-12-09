# Student Fee Ledger

School fee management system: .NET 10 API (EF Core + PostgreSQL + Redis) and
a React 18 + TypeScript frontend. See `AGENTS.md` for project rules.

## Local development with Docker (recommended)

Prerequisite: Docker Desktop (or Docker Engine + Compose v2).

```bash
# 1. Create your local environment file (development-only placeholders;
#    .env is git-ignored — never commit real secrets)
cp .env.example .env

# 2. Build and start PostgreSQL, Redis and the API
docker compose up -d --build

# 3. Check status / health
docker compose ps
docker compose logs -f api        # follow API logs (Ctrl+C to stop following)
```

Services:

| Service | Container | Host port | Notes |
| --- | --- | --- | --- |
| PostgreSQL 16 | `sfl-postgres` | `5432` (`POSTGRES_PORT`) | Data in named volume `pgdata` |
| Redis 7 | `sfl-redis` | `6379` (`REDIS_PORT`) | AOF persistence in volume `redis-data`; password from `.env` |
| API (.NET 10) | `sfl-api` | `8080` (`API_PORT`) | Waits for healthy PostgreSQL/Redis before starting |

The API listens on http://localhost:8080 inside the Compose network as
`http://+:8080` (`ASPNETCORE_URLS`). It connects to PostgreSQL as
`Host=postgres` and Redis as `redis:6379` via the `ConnectionStrings__*`
environment variables set in `docker-compose.yml` (values sourced from the
root `.env`). Outside Docker (`dotnet run`), `appsettings.json` defaults to
`localhost` for both.

The API container deliberately does **not** apply EF Core migrations on
startup — apply them explicitly (below).

### Shutdown

```bash
docker compose down            # stop containers, KEEP data volumes
docker compose down -v         # stop and DELETE all local data (fresh start)
```

### Useful commands

```bash
docker compose logs -f postgres redis
docker compose exec postgres psql -U ledger -d ledger
docker compose exec redis redis-cli -a "$REDIS_PASSWORD" ping
docker compose build api       # rebuild just the API image
```

## Production deployment

### Backend (Docker)

`docker-compose.prod.yml` is a self‑contained production stack
(PostgreSQL + Redis + API, internal‑only data services). All secrets are
**required environment variables** — Compose fails fast if any is missing;
nothing is hardcoded:

```bash
export POSTGRES_DB=ledger
export POSTGRES_USER=sfl
export POSTGRES_PASSWORD='<strong secret>'
export REDIS_PASSWORD='<strong secret>'
export CORS_ALLOWED_ORIGINS='https://your-frontend.vercel.app'
export API_PORT=8080   # optional, default 8080

docker compose -f docker-compose.prod.yml up -d --build
curl http://localhost:8080/health/ready   # {"status":"Healthy",...}
```

- The API runs as `ASPNETCORE_ENVIRONMENT=Production`, listens on
  `http://+:8080`, and applies EF migrations at startup
  (`Database__AutoMigrate=true` in the prod file; EF serializes concurrent
  migrators with a PostgreSQL advisory lock). Set it to `false` and apply
  migrations manually (below) if your platform runs a separate release step.
- PostgreSQL/Redis ports are **not published** in the prod file; only the
  API port is. Put TLS in front of it (platform routing or a reverse proxy).
- Managed‑service alternative: any Docker host (Render/Railway/Fly/Coolify
  style) can run `backend/Ledger.Api/Dockerfile` directly with these environment
  variables pointing at managed PostgreSQL/Redis:
  `ConnectionStrings__Postgres` (fallback: `ConnectionStrings__DefaultConnection`),
  `Redis__ConnectionString` (fallback: `ConnectionStrings__Redis`)
  (`... ,abortConnect=false`), `CORS_ALLOWED_ORIGINS` (comma‑separated
  exact frontend origins), `Database__AutoMigrate=true`,
  `ASPNETCORE_ENVIRONMENT=Production`, `ASPNETCORE_URLS=http://+:8080`.
- Health endpoints: `GET /health/live` (process only) and
  `GET /health/ready` (PostgreSQL + Redis checks) — wire these to your
  platform's health probes.

### Frontend (Vercel)

The Vite app is configured by `frontend/vercel.json` (framework, build
command, output dir, SPA fallback rewrite to `/index.html`):

1. Import the repository in Vercel with **Root Directory = `frontend`**
   (settings already in `vercel.json`: `npm ci`, `npm run build`, `dist`).
2. Set **Environment Variables**: `VITE_API_BASE_URL=https://<your-api-host>/api`.
   Production builds contain no localhost fallback — this variable is
   required (note: Vite env vars are baked in at build time).
3. Set the *backend's* `CORS_ALLOWED_ORIGINS` to your Vercel origin
   (e.g. `https://student-fee-ledger.vercel.app`) and redeploy the API.

Client‑side routes (`/students/:id`, …) work on refresh via the SPA
rewrite; API calls always go to the absolute `VITE_API_BASE_URL`.

### Troubleshooting

| Symptom | Check |
| --- | --- |
| `/health/ready` returns 503 / `Unhealthy` | `database` check: `ConnectionStrings__Postgres` (or `__DefaultConnection`) reachable? `redis` check: `Redis__ConnectionString` (or `ConnectionStrings__Redis`, password if set)? `docker compose logs api` |
| API starts but tables missing | Migrations are manual locally / gated in production: set `Database__AutoMigrate=true` or run `dotnet ef database update` (below) |
| Browser CORS errors | `CORS_ALLOWED_ORIGINS` must exactly match the frontend origin (scheme + host + port, no trailing slash); precedence: env var > `Cors:AllowedOrigins` config |
| `docker compose -f docker-compose.prod.yml` interpolation errors | Required env vars are unset — the `:?` guards fail fast by design |
| Frontend calls `localhost:8080` in production | `VITE_API_BASE_URL` was not set at build time (Vercel env vars apply to new deployments/builds) |
| Local `dotnet run` has no database | Connection strings now come only from the environment — export `ConnectionStrings__Postgres` / `Redis__ConnectionString` (legacy `__DefaultConnection` / `ConnectionStrings__Redis` also work), or use Docker Compose |

## Database migrations

Status: **one migration exists** — `20261209175229_InitialCreate` in
`backend/src/Ledger.Infrastructure/Persistence/Migrations/` — implementing
the final required schema (`branches`, `branch_receipt_counters`,
`programs`, `courses`, `students`, `student_courses`, `payments`,
`payment_reversals`; see `DECISIONS.md` §15) and matching the current EF
model (verified with `dotnet ef migrations has-pending-model-changes`).
Note: this baseline replaced an earlier pre‑production migration — if your
local database was created with the old schema, drop and recreate it
(`docker compose down -v` for dev data, then `up` + apply migrations);
there is no data‑preserving upgrade path because no production database
exists yet. Always generate new migrations from model changes rather than
editing the database by hand.

Apply migrations to the Docker PostgreSQL (its port is published on
localhost:5432). A design-time factory
(`LedgerDbContextFactory`) reads `LEDGER_CONNECTION_STRING`:

```bash
cd backend
# PowerShell (values must match your root .env):
$env:LEDGER_CONNECTION_STRING = "Host=localhost;Port=5432;Database=ledger;Username=ledger;Password=ledger"
dotnet ef database update --project src/Ledger.Infrastructure --startup-project src/Ledger.Infrastructure
```

Equivalent tools command for bash:

```bash
LEDGER_CONNECTION_STRING='Host=localhost;Port=5432;Database=ledger;Username=ledger;Password=ledger' \
  dotnet ef database update --project src/Ledger.Infrastructure --startup-project src/Ledger.Infrastructure
```

Create a new migration after changing entities/configurations:

```bash
dotnet ef migrations add <MigrationName> --project src/Ledger.Infrastructure --startup-project src/Ledger.Infrastructure
```

## Running without Docker

Backend (connection strings come from the environment only —
`appsettings.json` carries no credentials; DB registration is conditional,
so the API still starts without a database for tooling/OpenAPI):

```bash
cd backend
dotnet build Ledger.sln
dotnet run --project src/Ledger.Api   # http profile: http://localhost:8080
```

Tests:

```bash
dotnet test tests/Ledger.UnitTests/Ledger.UnitTests.csproj
# Live-PostgreSQL integration tests (gapless receipt counter etc.):
#   set LEDGER_TEST_CONNECTION_STRING to a disposable database first.
```

Frontend (integrated with the real API — see `frontend/README.md`).
It reads `VITE_API_BASE_URL` (default `http://localhost:8080/api`), and the
API's CORS policy allows the Vite dev/preview origins by default:

```bash
cd frontend
npm install
cp .env.example .env   # VITE_API_BASE_URL=http://localhost:8080/api
npm run dev            # http://localhost:5173
npm run build          # production build
npm test               # Vitest unit tests
```

## Security & production notes

- **No authentication/authorization is implemented** — it is not required
  by the current assignment. Do not expose the API beyond a trusted
  localhost/LAN network until auth is added.
- Compose publishes PostgreSQL/Redis/API ports on `127.0.0.1` only.
- Secrets come from the environment (root `.env` locally; your deployment
  platform in production). The credential strings committed in
  `appsettings.json`/the design‑time factory are development placeholders
  matching `.env.example` — override `ConnectionStrings__Postgres`
  and `Redis__ConnectionString` anywhere real. Never commit a filled `.env`.
- CORS allows only the configured origins (`Cors:AllowedOrigins`, default
  the Vite dev/preview origins on localhost).
- The API serves plain HTTP on 8080 locally; terminate TLS at a reverse
  proxy for any real deployment (the HTTPS‑redirection middleware passes
  through with a warning when no HTTPS port is configured).
- Redis is cache‑only and must never be used for financial locking or
  receipt numbering — correctness comes from PostgreSQL transactions,
  row locks and unique constraints.
- Migrations are applied manually (`dotnet ef database update`, see
  above); the API does not auto‑migrate on startup.

## Configuration reference (root `.env`)

| Variable | Default in `.env.example` | Used by |
| --- | --- | --- |
| `POSTGRES_DB` / `POSTGRES_USER` / `POSTGRES_PASSWORD` | `ledger` / `ledger` / `ledger` | PostgreSQL container, API connection string |
| `POSTGRES_PORT` | `5432` | Host port publishing |
| `REDIS_PASSWORD` / `REDIS_PORT` | `change-me-dev-only` / `6379` | Redis container, API connection string |
| `API_PORT` | `8080` | Host port publishing for the API |
| `ASPNETCORE_ENVIRONMENT` | `Development` | API environment |

All defaults are **development-only placeholders**. For anything beyond a
personal machine, supply real secrets via your deployment environment and
never commit them.
