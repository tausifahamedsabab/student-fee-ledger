# Student Fee Ledger — Frontend

React 18 + TypeScript (strict) + Vite + Tailwind CSS 4 + React Router +
Lucide React. School fee management admin dashboard, integrated with the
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
```

## Environment

Copy `.env.example` to `.env` and set the backend base URL:

```
VITE_API_BASE_URL=http://localhost:8080/api
```

The client (`src/api/client.ts`) reads this value and maps every non-2xx
RFC 7807 ProblemDetails response to a typed `ApiProblemError`
(`src/api/errorMapping.ts`). The API allows the Vite origins
(`http://localhost:5173`, `http://localhost:4173`) via its CORS policy
(`Cors:AllowedOrigins` in the backend).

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
GET  /branches?page=&pageSize=&activeOnly=        POST /branches
GET  /courses?branchId=&page=&pageSize=           POST /courses
POST /admissions                                  (student + enrollment atomically)
GET  /students?branchId=&search=&page=&pageSize=  GET /students/{id} (details + balances)
POST /enrollments                                 GET  /enrollments/{id}
POST /enrollments/{id}/courses                    POST /enrollments/{id}/cancel
POST /payments                                    GET  /payments/{id}
GET  /payments?enrollmentId=                      POST /payments/{id}/reversals
GET  /reports/daily-collection?branchId=&date=YYYY-MM-DD   (Asia/Dhaka business day)
```

List responses use the backend paging envelope
`{ items, totalCount, page, pageSize, totalPages }`.

## Pages & workflows

- **Setup** — create/list branches, create/list courses for the selected
  branch, select the active branch.
- **Admission** — register a student, select courses, discount %; the
  server snapshots fees and returns the authoritative breakdown/payable,
  shown on success. (A clearly-labelled preview is shown before submit.)
- **Students** — server search + pagination, row click opens details.
- **Student Details** — profile, enrollments with snapshotted courses and
  server balances (net paid / outstanding), payment history per enrollment,
  **collect payment** (server issues the gapless receipt number), **full
  payment reversal**, add course, cancel enrollment.
- **Daily Collection** — pick a Dhaka business date; totals, counts and
  per-method breakdown come from the server report (reversals excluded).

All forms validate before submit, disable while submitting (no duplicate
submissions), surface server field errors inline, and show success panels
for receipts/admissions.

## Structure

| Path | Purpose |
| --- | --- |
| `src/api/client.ts` | Typed fetch client (`apiClient.get/post`, `withQuery`), `VITE_API_BASE_URL` |
| `src/api/types.ts` | DTO types matching the backend contracts |
| `src/api/errorMapping.ts` | RFC 7807 `ProblemDetails` → `ApiProblemError`, user messages, field-error mapping |
| `src/api/services.ts` | Real API calls used by pages |
| `src/context/BranchContext.tsx` | Selected-branch state (API-backed), persisted to `localStorage` |
| `src/utils/money.ts` | Integer-Taka helpers + percent parsing/formatting (no float money math) |
| `src/utils/dhakaTime.ts` | Asia/Dhaka (UTC+6) business-day helpers |
| `src/hooks/useAsyncData.ts` | Loading/error/retry wrapper for service calls |
| `src/components/` | `Sidebar`, `Header`, `PageContainer`, `DataTable`, `FormField`, `StatCard`, layout + state views |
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
