# Student Fee Ledger — Frontend

React 18 + TypeScript (strict) + Vite + Tailwind CSS 4 + React Router +
Material Symbols icons. School fee management admin dashboard, integrated with the
real .NET backend API (no mock data).

## Run

Backend first (from the repository root):

```bash
cp .env.example .env
docker compose up -d --build   # PostgreSQL + Redis + API on http://localhost:8080
```

Then the frontend:

```bash
npm install
npm run dev        # http://localhost:5173
npm run build      # tsc -b && vite build
npm run lint
npm test           # Vitest unit tests (money, Dhaka time, error mapping)
npm run test:e2e:install   # one-time: download Playwright Chromium
npm run test:e2e           # Playwright browser tests (needs Docker stack up)
```

## Environment

Copy `.env.example` to `.env` and set the backend base URL:

```
VITE_API_BASE_URL=http://localhost:8080
```

(The client appends `/api` when the value does not already end with it.)

The client (`src/api/client.ts`) reads this value and maps every non-2xx
RFC 7807 ProblemDetails response to a typed `ApiProblemError`
(`src/api/errorMapping.ts`). The API allows the Vite origins
(`http://localhost:5173`, `http://localhost:4173`) via its CORS policy
(`Cors:AllowedOrigins` in the backend).

## End-to-end tests (Playwright)

`e2e/workflows.spec.ts` drives the real UI in Chromium (desktop + Pixel 7
mobile projects) against the real Docker Compose stack — no mocked API.
Start the stack first (`docker compose up -d --build` in the repo root; the
dev API applies migrations only when `DATABASE_AUTO_MIGRATE=true`), then:

```bash
npm run test:e2e:install   # first time only
npm run test:e2e
```

The serial suite covers: navigation, branch/program/course creation,
validation errors, admission with discount + server breakdown, search,
student details snapshots/due, payment collection (gapless receipt,
duplicate-submit prevention), persistence across refresh, reversal + due
restoration, second-reversal rejection, daily collection (Dhaka date), and
the mobile navigation drawer — with screenshots/traces retained on failure.
Each run creates uniquely named records; nothing is deleted afterwards
(the API intentionally has no delete endpoints). GitHub Actions runs the
same suite in the `e2e` CI job and uploads failure artifacts.

## Deploying to Vercel

`vercel.json` sets the Vite framework, `npm ci` + `npm run build`, output
`dist`, and an SPA rewrite to `/index.html` (client routes survive
refresh). In the Vercel project (Root Directory: `frontend`) set:

```
VITE_API_BASE_URL=https://<your-api-host>/api
```

Vite env vars are baked in at build time — changing the variable requires
a new deployment. Production builds have no localhost fallback. Also set
the backend's `CORS_ALLOWED_ORIGINS` to your Vercel origin. See the root
`README.md` "Production deployment" section for the full checklist.

## Backend contract

`src/api/types.ts` mirrors the backend DTOs in
`backend/src/Ledger.Api/Contracts/` exactly, and `src/api/services.ts` calls:

```
GET  /branches?page=&pageSize=                    POST /branches (code: exactly 3 chars)
GET  /programs?page=&pageSize=                    POST /programs
GET  /courses?programId=&page=&pageSize=          POST /courses
PATCH /courses/{id}                               (update current fee only, {fee})
POST /students                                    (canonical admission; /admissions alias kept)
GET  /students?branchId=&programId=&search=&page=&pageSize=
GET  /students/{id}                               (snapshotted courses, net paid, due)
POST /payments                                    (amount + idempotencyKey; 200 on replay)
GET  /payments?studentId=                         GET /payments/{id}
POST /payments/{id}/reversal                      (canonical singular; Idempotency-Key header preferred, 200 on replay; /reversals kept as alias)
GET  /branches/{branchId}/collections?date=YYYY-MM-DD   (canonical daily report, Asia/Dhaka business day; /reports/daily-collection kept as alias)
```

List responses use the backend paging envelope
`{ items, totalCount, page, pageSize, totalPages }`.

## Pages & workflows

- **Setup** — create/list branches (3‑numeric-digit codes), create/list programs,
  create/list courses per program, select the active branch.
- **Admission** — register a student (name, mobile, program, courses,
  discount %); the server snapshots per‑course fee/discount/payable and
  returns the authoritative totals, shown on success. (A clearly labelled
  preview is shown before submit.)
- **Students** — server search + pagination, row click opens details.
- **Student Details** — profile, snapshotted courses, server balances
  (net paid / due), payment history, **collect payment** (amount +
  idempotency key; server issues the gapless `CHAR(10)` receipt number and
  validates against the due), **full payment reversal** (idempotent).
- **Daily Collection** — pick a Dhaka business date; totals and counts
  come from the server report (gross collected, reversals made that day, and net amounts; payments received and reversals made are listed separately).

All forms validate before submit, disable while submitting (no duplicate
submissions), surface server field errors inline, and show success panels
for receipts/admissions.

## Structure

| Path | Purpose |
| --- | --- |
| `src/api/client.ts` | Typed fetch client (`apiClient.get/post/patch`, `withQuery`), `VITE_API_BASE_URL` |
| `src/api/types.ts` | DTO types matching the backend contracts |
| `src/api/errorMapping.ts` | RFC 7807 `ProblemDetails` → `ApiProblemError`, user messages, field-error mapping |
| `src/api/services.ts` | Real API calls used by pages |
| `src/context/BranchContext.tsx` | Selected-branch state (API-backed), persisted to `localStorage` |
| `src/utils/money.ts` | Integer-Taka helpers + percent parsing/formatting (no float money math) |
| `src/utils/dhakaTime.ts` | Asia/Dhaka (UTC+6) business-day helpers |
| `src/hooks/useAsyncData.ts` | Loading/error/retry wrapper for service calls |
| `src/components/` | `Sidebar`, `Header`, `PageContainer`, `DataTable`, `FormField`, `MSIcon`, `Toast`, `ErrorBoundary`, layout + state views |
| `src/pages/` | `Setup`, `Admission`, `Students`, `StudentDetails`, `DailyCollection` |

Routes: `/` → `/daily-collection`, `/setup`, `/admission`, `/students`,
`/students/:id`, `/daily-collection`.

## Domain rules honoured in the UI

- All money is whole Taka (`long`/`bigint` on the backend). The frontend
  formats and parses integer Taka only; authoritative fees, discounts and
  balances always come from backend responses (the admission preview is
  explicitly labelled non-authoritative).
- Discount percentages are decimals on the backend; the UI parses the
  percent string into integer basis points before sending.
- Business day is Asia/Dhaka; dates are displayed in Asia/Dhaka and the
  daily-collection date is sent as a Dhaka business date.
- Payments are never edited/deleted; corrections use reversals.
- Receipt numbers are gapless per branch (issued by the server's
  transactional counter).
