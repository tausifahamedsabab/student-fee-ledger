# Project rules
- Backend: C# .NET 10, ASP.NET Core Web API, EF Core + Npgsql, PostgreSQL, Redis. Runs on http://localhost:8080.
- Frontend: React 18 + TypeScript + Vite.
- Architecture: Domain / Application / Infrastructure / Api projects. Keep controllers thin.
- All money is whole Taka stored as bigint (long). Never use double for money.
- Discount rounding: Math.Round(value, MidpointRounding.AwayFromZero) on decimal. Never default banker's rounding.
- Receipt numbers must be gapless per branch: use a counter table updated with UPDATE ... RETURNING inside the same DB transaction as the payment insert. NEVER use a PostgreSQL sequence.
- Concurrency correctness must come from PostgreSQL (row locks, unique constraints), not Redis. Multiple app instances will run.
- All timestamps stored as timestamptz in UTC. Business "day" = Asia/Dhaka (UTC+6).
- Payments are never updated or deleted. Corrections happen through reversals.
- Errors returned as RFC 7807 ProblemDetails with correct status codes (400, 404, 409, 422).
- Make small changes per task. Do not refactor unrelated code.

