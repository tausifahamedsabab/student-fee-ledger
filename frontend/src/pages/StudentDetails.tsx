import { useCallback, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { createPayment, getPrograms, getStudentDetails, reversePayment } from '../api/services';
import type { Payment, PaymentHistoryItem } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { MSIcon } from '../components/MSIcon';
import { PageContainer } from '../components/PageContainer';
import { ErrorState } from '../components/StateViews';
import { useToast } from '../components/Toast';
import {
  inputClassName,
  PRIMARY_BUTTON_CLASSES,
  SECONDARY_BUTTON_CLASSES,
  DESTRUCTIVE_BUTTON_CLASSES,
} from '../components/formClasses';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { dhakaInputToIso, formatDhaka, formatDhakaDate } from '../utils/dhakaTime';
import { formatDiscountPercent, formatTaka, parseTakaInput } from '../utils/money';

/**
 * Fresh idempotency key per form opening. The key is kept in state across
 * retries/failures of that opening (so a retry replays instead of
 * double-charging) and regenerated only on the next opening after success.
 */
function newIdempotencyKey(): string {
  if (typeof globalThis.crypto?.randomUUID === 'function') {
    return globalThis.crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

export function StudentDetails() {
  const { id } = useParams<{ id: string }>();
  const { branches } = useBranch();
  const toast = useToast();

  const fetchDetails = useCallback(async () => getStudentDetails(id ?? ''), [id]);
  const { data: details, loading, error, reload: reloadDetails } = useAsyncData(fetchDetails);

  const fetchPrograms = useCallback(async () => {
    return (await getPrograms({ pageSize: 100 })).items;
  }, []);
  const { data: programsData } = useAsyncData(fetchPrograms);
  const programName =
    programsData?.find((p) => p.id === details?.student.programId)?.name ?? '—';
  const branch =
    branches.find((b) => b.id === details?.student.branchId) ?? null;
  const branchLabel = branch ? `${branch.name} (${branch.code})` : '—';

  // --- Collect payment ------------------------------------------------------
  const [collectOpen, setCollectOpen] = useState(false);
  const [collectAmount, setCollectAmount] = useState('');
  const [collectReceivedAt, setCollectReceivedAt] = useState('');
  const [collectKey, setCollectKey] = useState('');
  const [collectErrors, setCollectErrors] = useState<Record<string, string>>({});
  const [collectSubmitError, setCollectSubmitError] = useState<string | null>(null);
  const [collecting, setCollecting] = useState(false);
  const [lastReceipt, setLastReceipt] = useState<Payment | null>(null);

  // --- Reversal modal -------------------------------------------------------
  const [reversingPayment, setReversingPayment] = useState<PaymentHistoryItem | null>(null);
  const [reversalReason, setReversalReason] = useState('');
  const [reversalKey, setReversalKey] = useState('');
  const [reversalErrors, setReversalErrors] = useState<Record<string, string>>({});
  const [reversalSubmitError, setReversalSubmitError] = useState<string | null>(null);
  const [reversing, setReversing] = useState(false);

  const backLink = (
    <Link
      to="/students"
      className="inline-flex items-center gap-1 font-label text-label-lg text-primary transition-colors hover:text-primary-container"
    >
      <MSIcon name="arrow_back" className="text-[18px]" />
      Back to students
    </Link>
  );

  const openCollectForm = () => {
    // Idempotency-Key is generated when the form opens (per spec) and reused
    // for every retry of this opening until a success closes the form.
    setCollectKey(newIdempotencyKey());
    setCollectErrors({});
    setCollectSubmitError(null);
    setCollectOpen(true);
  };

  const handleCollectPayment = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (collecting || !details) return;

    const errors: Record<string, string> = {};
    const amount = parseTakaInput(collectAmount);
    if (amount === null || amount <= 0) {
      errors.amount = 'Enter a whole-Taka amount greater than zero.';
    } else if (amount > details.dueAmount) {
      errors.amount = `Amount cannot exceed the current due of ${formatTaka(details.dueAmount)}`;
    }

    let receivedAtUtc: string | undefined;
    if (collectReceivedAt) {
      const [datePart = '', timePart = ''] = collectReceivedAt.split('T');
      try {
        receivedAtUtc = dhakaInputToIso(datePart, timePart);
        if (new Date(receivedAtUtc).getTime() > Date.now()) {
          errors.receivedAt = 'Received time cannot be in the future.';
          receivedAtUtc = undefined;
        }
      } catch {
        errors.receivedAt = 'Enter a valid received date and time in Bangladesh time (BST).';
      }
    }

    setCollectErrors(errors);
    if (errors.amount || errors.receivedAt || amount === null) return;

    setCollecting(true);
    setCollectSubmitError(null);
    try {
      const payment = await createPayment({
        studentId: details.student.id,
        branchId: details.student.branchId,
        amount,
        idempotencyKey: collectKey,
        ...(receivedAtUtc ? { receivedAtUtc } : {}),
      });
      setLastReceipt(payment);
      setCollectAmount('');
      setCollectReceivedAt('');
      setCollectOpen(false);
      toast.success(
        payment.due !== null && payment.due !== undefined
          ? `Payment recorded — receipt ${payment.receiptNo} for ${formatTaka(payment.amount)}. Remaining due ${formatTaka(payment.due)}.`
          : `Payment recorded — receipt ${payment.receiptNo} for ${formatTaka(payment.amount)}.`,
      );
      reloadDetails();
    } catch (submitError) {
      // Keep the same idempotency key: retrying this form replays safely.
      if (isApiProblemError(submitError)) {
        setCollectErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      const message = getUserMessage(submitError);
      setCollectSubmitError(message);
      toast.error(message);
    } finally {
      setCollecting(false);
    }
  };

  const openReversalModal = (payment: PaymentHistoryItem) => {
    // Idempotency-Key generated when the modal opens; reused across retries.
    setReversalKey(newIdempotencyKey());
    setReversalReason('');
    setReversalErrors({});
    setReversalSubmitError(null);
    setReversingPayment(payment);
  };

  const handleReversePayment = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (reversing || !reversingPayment) return;

    const errors: Record<string, string> = {};
    if (!reversalReason.trim()) errors.reason = 'Please write a reason for reversal';
    setReversalErrors(errors);
    if (errors.reason) return;

    setReversing(true);
    setReversalSubmitError(null);
    try {
      await reversePayment(reversingPayment.id, {
        reason: reversalReason.trim(),
        idempotencyKey: reversalKey,
      });
      const receiptNo = reversingPayment.receiptNo;
      setReversingPayment(null);
      setReversalReason('');
      toast.success(`Payment ${receiptNo} reversed successfully.`);
      reloadDetails();
    } catch (submitError) {
      // Keep the same idempotency key on failure (safe replay on retry).
      if (isApiProblemError(submitError)) {
        setReversalErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      const message = getUserMessage(submitError);
      setReversalSubmitError(message);
      toast.error(message);
    } finally {
      setReversing(false);
    }
  };

  if (loading && !details) {
    return (
      <PageContainer title="Student details" description="Loading student ledger…">
        {backLink}
        <div className="grid gap-4" aria-label="Loading">
          <div className="h-40 animate-pulse rounded-xl bg-surface-container" />
          <div className="h-64 animate-pulse rounded-xl bg-surface-container" />
        </div>
      </PageContainer>
    );
  }

  if (error || !details) {
    return (
      <PageContainer title="Student details" description="Student ledger">
        {backLink}
        <div className="rounded-xl border border-outline-variant bg-surface-container-lowest">
          <ErrorState
            message={error ?? 'The requested student could not be loaded.'}
            onRetry={reloadDetails}
          />
        </div>
      </PageContainer>
    );
  }

  const { student, courses, netPaidAmount, dueAmount } = details;
  const payments = details.payments ?? [];
  const dueOutStanding = dueAmount > 0;

  const paymentColumns: DataTableColumn<PaymentHistoryItem>[] = [
    {
      key: 'receipt',
      header: 'Receipt No',
      render: (payment) => (
        <span
          className={`font-mono text-mono-sm tabular-nums ${
            payment.isReversed ? 'text-reversed' : 'text-on-surface'
          }`}
        >
          {payment.receiptNo}
        </span>
      ),
    },
    {
      key: 'amount',
      header: 'Amount',
      align: 'right',
      render: (payment) => (
        <span
          className={`font-mono text-mono-md tabular-nums ${
            payment.isReversed
              ? 'text-reversed line-through'
              : 'font-semibold text-on-surface'
          }`}
        >
          {formatTaka(payment.amount)}
        </span>
      ),
    },
    {
      key: 'received',
      header: 'Received at (BST)',
      render: (payment) => (
        <span className="flex flex-col">
          <span
            className={`font-mono text-mono-sm tabular-nums ${
              payment.isReversed ? 'text-reversed' : 'text-on-surface-variant'
            }`}
          >
            {formatDhaka(payment.receivedAtUtc)}
          </span>
          {payment.isReversed && payment.reversedAtUtc ? (
            <span className="font-body text-body-sm text-on-reversed-container/80">
              Reversed on {formatDhaka(payment.reversedAtUtc)}
              {payment.reversalReason ? ` — Reason: ${payment.reversalReason}` : ''}
            </span>
          ) : null}
        </span>
      ),
    },
    {
      key: 'branch',
      header: 'Branch',
      render: (payment) => (
        <span className={`font-body text-body-sm ${payment.isReversed ? 'text-reversed' : 'text-on-surface-variant'}`}>
          {payment.branchName}
        </span>
      ),
    },
    {
      key: 'status',
      header: 'Status',
      render: (payment) =>
        payment.isReversed ? (
          <span className="inline-flex items-center rounded-full bg-reversed-container px-2 py-1 font-label text-label-sm text-on-reversed-container">
            Reversed
          </span>
        ) : (
          <span className="inline-flex items-center rounded-full bg-success-container px-2 py-1 font-label text-label-sm text-on-success-container">
            Active
          </span>
        ),
    },
    {
      key: 'action',
      header: 'Action',
      align: 'right',
      render: (payment) =>
        payment.isReversed ? (
          <span className="font-label text-label-sm text-reversed">—</span>
        ) : (
          <button
            type="button"
            onClick={() => openReversalModal(payment)}
            className="inline-flex min-h-[32px] items-center gap-1 rounded-lg border border-error px-2.5 py-1 font-label text-label-sm text-error transition-colors duration-100 hover:bg-error-container/30"
          >
            <MSIcon name="undo" className="text-[16px]" />
            Reverse
          </button>
        ),
    },
  ];

  return (
    <PageContainer title="Student details" description={student.name}>
      {backLink}

      {lastReceipt ? (
        <div
          role="status"
          className="flex flex-wrap items-center gap-3 rounded-xl border border-success/30 bg-success-container px-4 py-3 text-on-success-container"
        >
          <MSIcon name="check_circle" className="shrink-0 text-[22px] text-success" />
          <span className="font-body text-body-md">
            Payment recorded — receipt{' '}
            <span className="font-mono font-semibold tabular-nums">{lastReceipt.receiptNo}</span> for{' '}
            {formatTaka(lastReceipt.amount)}.
            {lastReceipt.due !== null && lastReceipt.due !== undefined ? (
              <> Remaining due {formatTaka(lastReceipt.due)}.</>
            ) : null}
          </span>
          <button
            type="button"
            onClick={() => setLastReceipt(null)}
            className="ml-auto rounded-md p-1 hover:bg-success-container"
            aria-label="Dismiss receipt confirmation"
          >
            <MSIcon name="close" className="text-[18px]" />
          </button>
        </div>
      ) : null}

      {/* Profile (reference header card) */}
      <section className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="flex flex-col gap-1">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="font-headline text-headline-lg text-on-surface">{student.name}</h2>
              {student.discountPercent > 0 ? (
                <span className="inline-flex items-center rounded-full bg-secondary-container px-2 py-1 font-label text-label-sm text-on-secondary-container">
                  {formatDiscountPercent(student.discountPercent)} Discount
                </span>
              ) : null}
            </div>
            <p className="font-body text-body-md text-on-surface-variant">{programName}</p>
          </div>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3 sm:gap-8">
            <div className="flex flex-col gap-1">
              <span className="font-label text-label-sm text-on-surface-variant">Mobile Number</span>
              <span className="font-mono text-mono-md tabular-nums text-on-surface">{student.mobile}</span>
            </div>
            <div className="flex flex-col gap-1">
              <span className="font-label text-label-sm text-on-surface-variant">Admitted Branch</span>
              <span className="font-title text-title-sm text-on-surface">{branchLabel}</span>
            </div>
            <div className="flex flex-col gap-1">
              <span className="font-label text-label-sm text-on-surface-variant">Admission Date</span>
              <span className="font-mono text-mono-sm tabular-nums text-on-surface">{formatDhaka(student.createdAtUtc)}</span>
            </div>
          </div>
        </div>
        {!collectOpen ? (
          <div className="mt-4 flex justify-end">
            <button
              type="button"
              onClick={openCollectForm}
              disabled={!dueOutStanding}
              title={!dueOutStanding ? 'Nothing outstanding' : 'Collect a payment'}
              className={PRIMARY_BUTTON_CLASSES}
            >
              <MSIcon name="payments" className="text-[18px]" />
              Collect payment
            </button>
          </div>
        ) : null}
        <dl className="mt-4 grid gap-x-6 gap-y-2 border-t border-outline-variant/60 pt-4 text-sm sm:grid-cols-3">
          <div className="flex gap-2">
            <dt className="font-label text-label-md text-on-surface-variant">Program</dt>
            <dd className="font-body text-body-md text-on-surface">{programName}</dd>
          </div>
          <div className="flex gap-2">
            <dt className="font-label text-label-md text-on-surface-variant">Courses</dt>
            <dd className="font-body text-body-md text-on-surface">{courses.length} enrolled</dd>
          </div>
          <div className="flex gap-2">
            <dt className="font-label text-label-md text-on-surface-variant">Admitted</dt>
            <dd className="font-body text-body-md text-on-surface">{formatDhakaDate(student.createdAtUtc)}</dd>
          </div>
        </dl>
      </section>

      {/* Money summary (reference: Payable / Paid / Due) */}
      <section className="grid grid-cols-1 gap-4 sm:grid-cols-3" aria-label="Student balance summary">
        <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
          <span className="font-label text-label-md text-on-surface-variant">Total Payable</span>
          <span className="font-mono text-display-sm tabular-nums text-on-surface">{formatTaka(student.totalPayable)}</span>
        </div>
        <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
          <span className="font-label text-label-md text-on-surface-variant">Total Paid</span>
          <span className="font-mono text-display-sm tabular-nums text-success">{formatTaka(netPaidAmount)}</span>
        </div>
        <div
          className={`flex h-full flex-col justify-between gap-1 rounded-xl p-6 ${
            dueOutStanding
              ? 'border-2 border-error bg-error-container/25'
              : 'border-2 border-success bg-success-container/30'
          }`}
        >
          <div className="flex items-center justify-between gap-2">
            <span className={`font-label text-label-md ${dueOutStanding ? 'text-error' : 'text-success'}`}>Due</span>
            <MSIcon
              name={dueOutStanding ? 'error_outline' : 'check_circle'}
              className={`text-[18px] ${dueOutStanding ? 'text-error' : 'text-success'}`}
            />
          </div>
          <span className={`font-mono text-display-sm tabular-nums ${dueOutStanding ? 'text-error' : 'text-success'}`}>
            {formatTaka(dueAmount)}
          </span>
          <span className="font-body text-body-sm text-on-surface-variant">
            {dueAmount > 0 ? 'Calculated by the server' : dueAmount < 0 ? 'Credit balance' : 'Paid in full'}
          </span>
        </div>
      </section>

      <div className="grid items-start gap-6 lg:grid-cols-12">
        <div className="flex min-w-0 flex-col gap-6 lg:col-span-8">
          {/* Fee breakdown */}
          <section aria-labelledby="student-courses">
            <h2 id="student-courses" className="mb-3 font-headline text-title-lg text-on-surface">
              Fee Breakdown
            </h2>
            <DataTable
              columns={[
                {
                  key: 'course',
                  header: 'Course',
                  render: (sc) => <span className="font-body text-body-md text-on-surface">{sc.courseName}</span>,
                },
                {
                  key: 'fee',
                  header: 'Fee',
                  align: 'right',
                  render: (sc) => (
                    <span className="font-mono text-mono-md tabular-nums text-on-surface-variant">{formatTaka(sc.feeAmount)}</span>
                  ),
                },
                {
                  key: 'discount',
                  header: 'Discount',
                  align: 'right',
                  render: (sc) => (
                    <span className="font-mono text-mono-md tabular-nums text-success">
                      {sc.discountAmount > 0 ? `−${formatTaka(sc.discountAmount)}` : formatTaka(0)}
                    </span>
                  ),
                },
                {
                  key: 'payable',
                  header: 'Payable',
                  align: 'right',
                  render: (sc) => (
                    <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(sc.payableAmount)}</span>
                  ),
                },
              ]}
              rows={courses}
              rowKey={(sc) => sc.id}
              emptyTitle="No courses"
              emptyDescription="This student has no snapshotted courses."
            />
            <div className="mt-2 flex flex-wrap items-center justify-between gap-2 px-1 font-body text-body-sm text-on-surface-variant">
              <span>Fees are locked at the time of admission.</span>
              <span className="font-mono tabular-nums">
                Total fees {formatTaka(student.totalFee)} · Discount {formatTaka(student.totalDiscount)} · Payable{' '}
                {formatTaka(student.totalPayable)}
              </span>
            </div>
          </section>

          {/* Payment history */}
          <section aria-labelledby="student-payments">
            <h2 id="student-payments" className="mb-3 font-headline text-title-lg text-on-surface">
              Payment History
            </h2>
            <DataTable
              columns={paymentColumns}
              rows={payments}
              rowKey={(payment) => payment.id}
              loading={loading}
              emptyTitle="No payments yet"
              emptyDescription="Recorded receipts for this student will appear here."
            />
            <p className="mt-2 px-1 font-body text-body-sm text-on-surface-variant">
              Payments are permanent ledger entries: they are never edited or deleted. Mistakes are
              corrected with a full reversal, shown as “Reversed” above.
            </p>
          </section>
        </div>

        {/* Collect payment card (reference aside) */}
        {collectOpen ? (
          <aside className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6 lg:sticky lg:top-24 lg:col-span-4">
            <h2 className="border-b border-outline-variant/60 pb-4 font-headline text-title-lg text-on-surface">
              Collect Payment
            </h2>
            <form
              onSubmit={(event) => void handleCollectPayment(event)}
              noValidate
              className="mt-4 flex flex-col gap-4"
            >
              <div className="flex items-center justify-between gap-2 rounded-lg bg-error-container/25 px-4 py-2">
                <span className="font-label text-label-md text-on-surface-variant">Current due:</span>
                <span className="font-mono text-mono-md tabular-nums text-error">{formatTaka(dueAmount)}</span>
              </div>

              {collectSubmitError ? (
                <p role="alert" className="rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">
                  {collectSubmitError}
                </p>
              ) : null}

              <div className="flex flex-col gap-1">
                <label htmlFor="collect-amount" className="font-label text-label-md text-on-surface">
                  Amount (Taka)
                  <span className="ml-1 text-error" aria-hidden="true">*</span>
                </label>
                <div className="relative">
                  <span aria-hidden="true" className="absolute left-3 top-1/2 -translate-y-1/2 font-mono text-mono-md text-on-surface-variant">
                    ৳
                  </span>
                  <input
                    id="collect-amount"
                    type="text"
                    inputMode="numeric"
                    value={collectAmount}
                    onChange={(event) => setCollectAmount(event.target.value)}
                    placeholder="e.g. 2500"
                    className={`${inputClassName(collectErrors.amount)} pl-8 text-right font-mono tabular-nums`}
                  />
                </div>
                {collectErrors.amount ? (
                  <p role="alert" className="font-body text-body-sm text-error">{collectErrors.amount}</p>
                ) : null}
              </div>

              <FormField
                label="Received at · Bangladesh time (BST)"
                htmlFor="collect-received-at"
                error={collectErrors.receivedAt}
                hint="Leave empty to use current time. Future time is not allowed."
              >
                <input
                  id="collect-received-at"
                  type="datetime-local"
                  value={collectReceivedAt}
                  onChange={(event) => setCollectReceivedAt(event.target.value)}
                  className={`${inputClassName(collectErrors.receivedAt)} font-mono tabular-nums`}
                />
              </FormField>

              <div className="flex flex-col gap-1 rounded-lg bg-surface-container-low px-4 py-2">
                <span className="font-label text-label-sm text-on-surface-variant">Collecting branch:</span>
                <span className="font-title text-title-sm text-on-surface">{branchLabel}</span>
              </div>

              <div className="flex flex-col gap-2 pt-1">
                <button type="submit" disabled={collecting} className={`${PRIMARY_BUTTON_CLASSES} w-full min-h-[44px]`}>
                  {collecting ? (
                    <>
                      <MSIcon name="progress_activity" className="animate-spin text-[18px]" />
                      Recording…
                    </>
                  ) : (
                    'Record payment'
                  )}
                </button>
                <button
                  type="button"
                  disabled={collecting}
                  onClick={() => setCollectOpen(false)}
                  className={`${SECONDARY_BUTTON_CLASSES} w-full`}
                >
                  Cancel
                </button>
              </div>
              <p className="font-body text-body-sm text-on-surface-variant">
                The server assigns the next gapless receipt number for this branch and validates the
                amount against the due. Retrying this same submission is safe (idempotency key).
              </p>
            </form>
          </aside>
        ) : null}
      </div>

      {/* Reverse confirmation modal (reference: reverse-modal-overlay) */}
      {reversingPayment ? (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-on-surface/40 p-4 print:hidden">
          <div
            role="dialog"
            aria-modal="true"
            aria-label={`Reverse payment ${reversingPayment.receiptNo}`}
            className="flex w-full max-w-md flex-col gap-4 rounded-xl border border-outline-variant bg-surface-container-lowest p-6 shadow-xl"
          >
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <span className="flex h-9 w-9 items-center justify-center rounded-full bg-error-container text-error">
                  <MSIcon name="undo" className="text-[18px]" />
                </span>
                <h2 className="font-headline text-headline-md text-on-surface">Reverse payment?</h2>
              </div>
              <button
                type="button"
                aria-label="Close reversal"
                onClick={() => setReversingPayment(null)}
                className="inline-flex h-8 w-8 items-center justify-center rounded-lg text-on-surface-variant hover:bg-surface-container-low"
              >
                <MSIcon name="close" className="text-[18px]" />
              </button>
            </div>

            <div className="grid grid-cols-2 gap-3 rounded-lg border border-outline-variant/60 bg-surface-container-low p-4">
              <div className="flex flex-col gap-1">
                <span className="font-label text-label-sm text-on-surface-variant">Receipt No</span>
                <span className="font-mono text-mono-md tabular-nums text-on-surface">{reversingPayment.receiptNo}</span>
              </div>
              <div className="flex flex-col gap-1 text-right">
                <span className="font-label text-label-sm text-on-surface-variant">Amount</span>
                <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(reversingPayment.amount)}</span>
              </div>
              <div className="flex flex-col gap-1">
                <span className="font-label text-label-sm text-on-surface-variant">Received at</span>
                <span className="font-mono text-mono-sm tabular-nums text-on-surface">{formatDhaka(reversingPayment.receivedAtUtc)}</span>
              </div>
              <div className="flex flex-col gap-1 text-right">
                <span className="font-label text-label-sm text-on-surface-variant">Branch</span>
                <span className="font-title text-title-sm text-on-surface">{reversingPayment.branchName}</span>
              </div>
            </div>

            <form onSubmit={(event) => void handleReversePayment(event)} noValidate className="flex flex-col gap-4">
              {reversalSubmitError ? (
                <p role="alert" className="rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">
                  {reversalSubmitError}
                </p>
              ) : null}
              <div className="flex flex-col gap-1">
                <label htmlFor="reversal-reason" className="font-label text-label-md text-on-surface">
                  Reason
                  <span className="ml-1 text-error" aria-hidden="true">*</span>
                </label>
                <textarea
                  id="reversal-reason"
                  rows={3}
                  value={reversalReason}
                  onChange={(event) => setReversalReason(event.target.value)}
                  placeholder="e.g. Wrong student, wrong amount"
                  className={inputClassName(reversalErrors.reason)}
                />
                {reversalErrors.reason ? (
                  <p role="alert" className="font-body text-body-sm text-error">{reversalErrors.reason}</p>
                ) : null}
              </div>
              <div className="flex items-start gap-2 rounded-lg border border-warning/40 bg-warning-container/45 px-4 py-2">
                <MSIcon name="warning" className="mt-0.5 shrink-0 text-[18px] text-warning" />
                <p className="font-body text-body-sm text-on-warning-container">
                  A reversed payment cannot be restored. The receipt number will not be reused.
                </p>
              </div>
              <div className="flex flex-wrap items-center justify-end gap-2">
                <button
                  type="button"
                  disabled={reversing}
                  onClick={() => setReversingPayment(null)}
                  className={SECONDARY_BUTTON_CLASSES}
                >
                  Cancel
                </button>
                <button type="submit" disabled={reversing} className={DESTRUCTIVE_BUTTON_CLASSES}>
                  {reversing ? 'Reversing…' : 'Confirm reversal'}
                </button>
              </div>
            </form>
          </div>
        </div>
      ) : null}

    </PageContainer>
  );
}
