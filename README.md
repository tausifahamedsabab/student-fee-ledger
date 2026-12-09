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
| PostgreSQL 17 | `sfl-postgres` | `5432` (`POSTGRES_PORT`) | Data in named volume `postgres-data` |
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
docker compose exec postgres psql -U postgres -d student_fee_ledger
docker compose exec redis redis-cli -a "$REDIS_PASSWORD" ping
docker compose build api       # rebuild just the API image
```

## Database migrations

Status: **one migration exists** — `20261209160326_InitialCreate` in
`backend/src/Ledger.Infrastructure/Persistence/Migrations/` — and it matches
the current EF model (verified with
`dotnet ef migrations has-pending-model-changes`). The schema is therefore
usable, but treat it as the initial baseline: always generate new migrations
from model changes rather than editing the database by hand.

Apply migrations to the Docker PostgreSQL (its port is published on
localhost:5432). A design-time factory
(`LedgerDbContextFactory`) reads `LEDGER_CONNECTION_STRING`:

```bash
cd backend
# PowerShell (values must match your root .env):
$env:LEDGER_CONNECTION_STRING = "Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=change-me-dev-only"
dotnet ef database update --project src/Ledger.Infrastructure --startup-project src/Ledger.Infrastructure
```

Equivalent tools command for bash:

```bash
LEDGER_CONNECTION_STRING='Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=change-me-dev-only' \
  dotnet ef database update --project src/Ledger.Infrastructure --startup-project src/Ledger.Infrastructure
```

Create a new migration after changing entities/configurations:

```bash
dotnet ef migrations add <MigrationName> --project src/Ledger.Infrastructure --startup-project src/Ledger.Infrastructure
```

## Running without Docker

Backend (requires reachable PostgreSQL/Redis, or remove
`ConnectionStrings` from `appsettings.json` — DB registration is conditional):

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
  matching `.env.example` — override `ConnectionStrings__DefaultConnection`
  and `ConnectionStrings__Redis` anywhere real. Never commit a filled `.env`.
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
| `POSTGRES_DB` / `POSTGRES_USER` / `POSTGRES_PASSWORD` | `student_fee_ledger` / `postgres` / `change-me-dev-only` | PostgreSQL container, API connection string |
| `POSTGRES_PORT` | `5432` | Host port publishing |
| `REDIS_PASSWORD` / `REDIS_PORT` | `change-me-dev-only` / `6379` | Redis container, API connection string |
| `API_PORT` | `8080` | Host port publishing for the API |
| `ASPNETCORE_ENVIRONMENT` | `Development` | API environment |

All defaults are **development-only placeholders**. For anything beyond a
personal machine, supply real secrets via your deployment environment and
never commit them.
