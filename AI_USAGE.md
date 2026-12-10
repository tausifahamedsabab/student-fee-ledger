# AI usage record

This project was built with AI assistance: Muse Spark via OpenCode for implementation, Claude (claude.ai) for planning and independent review, and Google Stitch for the supplied design slides. A human directed the work task by task using written specifications. This file records what the tools were used for, how the work was verified, and the mistakes that were caught. Detail lives in `notes/ai-mistakes.md`; architecture rationale lives in `DECISIONS.md`.

## Tools

* **OpenCode (Muse Spark)**: code implementation, test writing and debugging, running the verification suites, and documentation drafting.
* **Claude (claude.ai)**: project planning and phase-by-phase prompt drafting for OpenCode, the `AGENTS.md` rules, Stitch design prompts, and independent review of the repository and of the OpenCode agent's own audit reports against the assignment specification.
* **Google Stitch**: the supplied design-reference slides (`design-reference/`, untracked) and design-system guideline that the frontend was aligned to. No Stitch-generated code was committed; the React implementation was written against the slides.

## Use cases

* Project scaffolding and boilerplate: React/Vite frontend foundation, the .NET Clean Architecture (Domain / Application / Infrastructure / Api) skeleton, EF Core configurations, Docker files.
* Backend implementation assistance: setup, admission, student, payment, reversal and daily-report services, transactional receipt allocation, idempotency and locking design, RFC 7807 error mapping, Redis list cache.
* Test creation and debugging: backend unit tests, live-PostgreSQL concurrency and integration suites, Playwright E2E workflows, and CI-failure diagnosis (for example the reversal read-after-commit race fixed in `f816af7`).
* Frontend UI implementation: first build against assumed contracts (later replaced by the real API), mock-data removal during integration, and the final "Dhaka Ledger" design alignment of all pages.
* Documentation assistance: this file, `DECISIONS.md`, `README.md`, drafted from verified source state.

## Mistakes and verification

AI-generated mistakes did occur. Many were caught by running the code; the most serious ones were caught only by comparing the code line by line against the written specification. They are recorded chronologically in `notes/ai-mistakes.md`.

**Caught by execution:**

* per-line discount rounding (line items stopped summing to the total)
* the concurrent-reversal race
* branch-code contract drift
* frontend/backend DTO drift
* an invalid date format in a new test
* duplicate accessible names and duplicated feedback in the UI

**Caught by specification review (the tests were green):**

A final spec-compliance review found four deviations that the AI's own test suites did not catch, because the tests encoded the same misreading:

1. `POST /students/{studentId}/payments` did not exist; only `POST /payments` with the student id in the body.
2. A payment was forced onto the student's admission branch. The specification lets a student pay at any branch's counter, with the payment and its receipt number under the cashier's selected branch.
3. Reversing an already-reversed payment returned 422; the specification requires 409.
4. The payment timestamp field was named `receivedAtUtc` instead of `receivedAt`, any non-UTC offset was rejected, and the backend did not reject a future timestamp.

The AI agent's earlier audit report had declared the work complete. All four were fixed with updated tests, and `DECISIONS.md` and `README.md` were re-aligned.

**Other incidents in the same pass:**

* An automated line-ending normalization silently dropped the unprefixed route aliases from controllers. This was caught by checking the diff, and the aliases were re-added.
* An editor format-on-save (Prettier) renumbered `DECISIONS.md` and broke its cross-references. This was caught in `git diff` and reverted.

**Verification routine:** every milestone was verified by running the relevant suites: `dotnet build`, backend unit and live integration tests (environment-gated, so counts were checked), frontend `tsc` / ESLint / Vitest / production build, Docker health checks, and Playwright E2E against the real stack. The latest verified results (154 backend unit, 68 live integration, 21 frontend unit, 30/30 E2E) are recorded in `README.md` as a point-in-time snapshot, not a guarantee.

## Lessons carried forward

* Backend DTOs and controllers are the contract source of truth; frontend types drift silently unless re-checked against them.
* AI-written tests can lock in the AI's own misreading of the specification. Compare each endpoint, status code and field name against the written spec instead of trusting green tests or the agent's self-reported "complete".
* Concurrency bugs hide behind sequential and unit tests; post-lock re-reads and live-PostgreSQL races are required to surface them.
* Money allocation must start from the rounded total (largest remainder), not per-line rounding, or line items stop summing to the total.
* Environment-gated tests can "pass" without running; always confirm the reported test count matches the suite size.
* Playwright strict mode is a useful tripwire for duplicate accessible names and duplicated user feedback.
* Automated formatting and line-ending changes can silently change files; always review `git diff` before committing.

## Human role and limitations

The human directed each phase using specifications drafted with Claude's help (including `AGENTS.md`), reviewed intermediate reports, ran independent checks against the assignment specification, and made the final review and submission decisions. Known limitations: no authentication or authorization is implemented (see `DECISIONS.md` and "Production Improvements"); the frontend admission fee preview is non-authoritative (server totals always win); committed configuration contains development-only placeholder credentials matching `.env.example`.