-- Receipt-gap verification for one k6 load-test run.
-- psql variables (see verify-receipts.ps1):
--   run_prefix     e.g. k6-r202612101200001234  (idempotency keys: <prefix>-vu<VU>-it<ITER>)
--   branch_id      dedicated test branch id
--   expected_count successful payments reported by k6 (-1 = do not compare)
--
-- Checks, for payments of this run only: count matches k6 successes,
-- receipt numbers are distinct, serials form a gapless range
-- (max-min+1 == count), and the branch counter has reached max serial.

WITH run_payments AS (
    SELECT
        receipt_no,
        substring(receipt_no from 4)::bigint AS serial
    FROM payments
    WHERE branch_id = :'branch_id'::uuid
      AND idempotency_key LIKE (:'run_prefix' || '-%')
),
stats AS (
    SELECT
        COUNT(*) AS run_count,
        COUNT(DISTINCT receipt_no) AS distinct_receipts,
        MIN(serial) AS min_serial,
        MAX(serial) AS max_serial,
        COALESCE(MAX(serial) - MIN(serial) + 1, 0) - COUNT(*) AS missing_serials
    FROM run_payments
),
counter AS (
    SELECT last_number FROM branch_receipt_counters WHERE branch_id = :'branch_id'::uuid
)
SELECT
    s.run_count AS run_payment_count,
    :'expected_count'::integer AS expected_count,
    s.distinct_receipts,
    s.min_serial,
    s.max_serial,
    s.missing_serials,
    c.last_number AS counter_last_number,
    CASE
        WHEN s.run_count = 0 THEN 'FAIL (no run payments found)'
        WHEN :'expected_count'::integer >= 0 AND s.run_count <> :'expected_count'::integer THEN 'FAIL (count mismatch vs k6)'
        WHEN s.distinct_receipts <> s.run_count THEN 'FAIL (duplicate receipt numbers)'
        WHEN s.missing_serials <> 0 THEN 'FAIL (gaps in receipt serials)'
        WHEN c.last_number < s.max_serial THEN 'FAIL (counter behind max serial)'
        ELSE 'PASS'
    END AS verdict
FROM stats s, counter c;
