# AI mistakes caught and corrected

Verified incidents only, in chronological order. Sources: `DECISIONS.md`
section references, Git history, and test-suite output. Examples that were
considered but never actually occurred (e.g. a PostgreSQL-sequence receipt
implementation, an N+1 query in student search) are intentionally not listed.

## 1. Per-line discount rounding broke total consistency (B4)

- **Wrong:** the first fee calculation rounded each course's discount
  independently, so per-course discounts could fail to sum to the
  correctly rounded total discount.
- **Detected:** during the B4 fee-calculator design review; recorded in
  `DECISIONS.md` §20.
- **Changed:** total discount is computed once on summed fees
  (`AwayFromZero`) and allocated by largest remainder (ties by original
  order), guaranteeing the lines sum exactly to the student total.
- **Lesson:** allocate from the rounded total; never round lines
  independently when they must sum to a total.

## 2. Frontend built against assumed contracts; contracts drifted repeatedly

- **Wrong:** the frontend was first built against mock data and assumed DTOs
  (`DECISIONS.md` §9). Later backend milestones (B5 list projection, B6/B7
  enriched payment/reversal responses, B8 gross/net daily semantics) again
  left the frontend types/services behind the real contracts.
- **Detected:** source inspection against controllers/DTOs during the
  alignment milestones and the final frontend implementation; several
  endpoints additionally used legacy aliases instead of canonical routes.
- **Changed:** types/services rewritten to the current DTOs (canonical
  admission, singular reversal with `Idempotency-Key` header, daily
  gross/net/reversals fields, course-fee `PATCH`).
- **Lesson:** backend DTOs are the source of truth — re-verify frontend
  types against them at every backend change.

## 3. Concurrent-reversal read-after-commit race (CI failure)

- **Wrong:** when the loser of a concurrent reversal race read the payment
  after the winner had committed, the pre-check missed the existing
  reversal and the loser surfaced “already reversed” instead of replaying
  the winner's record (`DECISIONS.md` §23a, §24).
- **Detected:** CI run failure, reproduced with deterministic unit tests
  plus the live concurrency suite; fixed in commit `f816af7`.
- **Changed:** the reversal transaction locks the student row first, then
  re-reads reversal state by idempotency key and by payment before
  inserting, with unique-index arbitration as backstop.
- **Lesson:** checks performed before a lock are not valid under
  concurrency; re-read authoritative state after locking.

## 4. Branch-code validation drift in tests and UI (B3)

- **Wrong:** after B3 made branch codes exactly three numeric digits, the
  E2E helper still generated letter codes and the Setup form still accepted
  letters; the program form also lacked the first-course fields the B3
  `POST /programs` contract requires (`DECISIONS.md` §23b).
- **Detected:** CI/E2E failures against the real API (400 field errors).
- **Changed:** E2E helper generates numeric codes; Setup collects a
  required first course (name + positive fee); the UI validation was later
  aligned to `^\d{3}$` with the server's message.
- **Lesson:** when a backend validation rule changes, update test fixtures
  and client validation in the same change — the server's 400 is the spec.

## 5. Playwright suite found real frontend bugs (§19)

- **Wrong:** (a) the layout unmounted the current page during background
  branch reloads, eating success feedback; (b) `getBranches` truncated at
  the server's 100-item page size, so a selected branch could vanish.
- **Detected:** while building the Playwright E2E suite (`DECISIONS.md` §19).
- **Changed:** page stays mounted during background branch reloads; the
  branch list pages through all results.
- **Lesson:** browser tests against the real API catch lifecycle bugs that
  unit tests and API-level checks miss.

## 6. Invalid date format inside a new B8 test

- **Wrong:** a new daily-collection integration test formatted the query
  date as `yyyy-MM-DD` (literal “DD”), so the server correctly returned 400.
- **Detected:** first live run of the new test (HTTP 400 from `GetFromJsonAsync`).
- **Changed:** corrected to `yyyy-MM-dd` in the test only; server behavior
  was right and unchanged.
- **Lesson:** when a new test fails with a validation error, check the
  test's own inputs before questioning the server.

## 7. Duplicate accessible names and duplicated feedback (frontend redesign)

- **Wrong:** Setup had two buttons both named “Add course” (dynamic-row
  button and submit), and toast notifications duplicated inline success
  messages verbatim; Playwright strict mode rejected the ambiguous locators.
  Separately, the B8 daily view legitimately shows one receipt in both the
  payments and reversals tables, making a bare `getByText(receiptNo)`
  ambiguous.
- **Detected:** Playwright strict-mode violations during the 28-test E2E run.
- **Changed:** renamed the row button to “Add another course”, removed
  toasts that duplicate inline success/error surfaces (toasts remain where
  they are the only feedback), and updated the daily test to `.first()`
  with a comment explaining the B8 semantics (commit `6930bb7`).
- **Lesson:** one visible confirmation per outcome, and unique accessible
  names — strict-mode E2E errors are usually real UX duplication.
