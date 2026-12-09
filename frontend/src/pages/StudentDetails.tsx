import { useCallback, useState, type FormEvent } from 'react';
import {
  ArrowLeft,
  BadgePercent,
  Banknote,
  CircleCheck,
  Phone,
  ReceiptText,
  RotateCcw,
  Wallet,
  X,
} from 'lucide-react';
import { Link, useParams } from 'react-router-dom';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { createPayment, getPrograms, getStudentDetails, listPaymentsByStudent, reversePayment } from '../api/services';
import type { Payment } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { inputClassName } from '../components/formClasses';
import { PageContainer } from '../components/PageContainer';
import { ErrorState, InfoBanner } from '../components/StateViews';
import { StatCard } from '../components/StatCard';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatDhakaDate, formatDhakaDateTime } from '../utils/dhakaTime';
import { formatDiscountPercent, formatTaka, parseTakaInput } from '../utils/money';

function initials(name: string): string {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0]?.toUpperCase() ?? '')
    .join('');
}

/** Fresh idempotency key per submission attempt (stable across retries of that attempt). */
function newIdempotencyKey(): string {
  return globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

export function StudentDetails() {
  const { id } = useParams<{ id: string }>();

  const fetchDetails = useCallback(async () => getStudentDetails(id ?? ''), [id]);
  const { data: details, loading, error, reload: reloadDetails } = useAsyncData(fetchDetails);

  const fetchPrograms = useCallback(async () => {
    return (await getPrograms({ pageSize: 100 })).items;
  }, []);
  const { data: programsData } = useAsyncData(fetchPrograms);
  const programName =
    programsData?.find((p) => p.id === details?.student.programId)?.name ?? '—';

  const fetchPayments = useCallback(async (): Promise<Payment[]> => {
    if (!id) return [];
    return listPaymentsByStudent(id);
  }, [id]);
  const {
    data: paymentsData,
    loading: paymentsLoading,
    error: paymentsError,
    reload: reloadPayments,
  } = useAsyncData(fetchPayments);
  const payments = paymentsData ?? [];

  const reloadAll = useCallback(() => {
    reloadDetails();
    reloadPayments();
  }, [reloadDetails, reloadPayments]);

  // Collect-payment form (key generated when the form is opened; reused on
  // retry so a double-submit replays instead of double-charging).
  const [collectOpen, setCollectOpen] = useState(false);
  const [collectAmount, setCollectAmount] = useState('');
  const [collectKey, setCollectKey] = useState('');
  const [collectErrors, setCollectErrors] = useState<Record<string, string>>({});
  const [collecting, setCollecting] = useState(false);
  const [lastReceipt, setLastReceipt] = useState<Payment | null>(null);

  // Reversal form
  const [reversingPaymentId, setReversingPaymentId] = useState<string | null>(null);
  const [reversalReason, setReversalReason] = useState('');
  const [reversalKey, setReversalKey] = useState('');
  const [reversalErrors, setReversalErrors] = useState<Record<string, string>>({});
  const [reversing, setReversing] = useState(false);

  const [actionError, setActionError] = useState<string | null>(null);

  const backLink = (
    <Link
      to="/students"
      className="inline-flex items-center gap-2 text-sm font-medium text-indigo-600 hover:text-indigo-500"
    >
      <ArrowLeft className="h-4 w-4" aria-hidden="true" />
      Back to students
    </Link>
  );

  const openCollectForm = () => {
    setCollectKey(newIdempotencyKey());
    setCollectErrors({});
    setActionError(null);
    setCollectOpen(true);
  };

  const handleCollectPayment = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (collecting || !details) return;

    const errors: Record<string, string> = {};
    const amount = parseTakaInput(collectAmount);
    if (amount === null || amount <= 0) errors.amount = 'Enter a whole-Taka amount greater than zero.';
    setCollectErrors(errors);
    if (errors.amount || amount === null) return;

    setCollecting(true);
    setActionError(null);
    try {
      const payment = await createPayment({
        studentId: details.student.id,
        branchId: details.student.branchId,
        amount,
        idempotencyKey: collectKey,
      });
      setLastReceipt(payment);
      setCollectAmount('');
      setCollectOpen(false);
      reloadAll();
    } catch (submitError) {
      if (isApiProblemError(submitError)) {
        setCollectErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      setActionError(getUserMessage(submitError));
    } finally {
      setCollecting(false);
    }
  };

  const openReversalForm = (paymentId: string) => {
    setReversalKey(newIdempotencyKey());
    setReversalReason('');
    setReversalErrors({});
    setActionError(null);
    setReversingPaymentId(paymentId);
  };

  const handleReversePayment = async (event: FormEvent<HTMLFormElement>, payment: Payment) => {
    event.preventDefault();
    if (reversing) return;

    const errors: Record<string, string> = {};
    if (!reversalReason.trim()) errors.reason = 'A reason is required.';
    setReversalErrors(errors);
    if (errors.reason) return;

    setReversing(true);
    setActionError(null);
    try {
      await reversePayment(payment.id, {
        reason: reversalReason.trim(),
        idempotencyKey: reversalKey,
      });
      setReversingPaymentId(null);
      setReversalReason('');
      reloadAll();
    } catch (submitError) {
      if (isApiProblemError(submitError)) {
        setReversalErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      setActionError(getUserMessage(submitError));
    } finally {
      setReversing(false);
    }
  };

  if (loading && !details) {
    return (
      <PageContainer title="Student details" description="Loading student ledger…">
        {backLink}
        <div className="grid gap-4" aria-label="Loading">
          <div className="h-40 animate-pulse rounded-xl bg-slate-200/70" />
          <div className="h-64 animate-pulse rounded-xl bg-slate-200/70" />
        </div>
      </PageContainer>
    );
  }

  if (error || !details) {
    return (
      <PageContainer title="Student details" description="Student ledger">
        {backLink}
        <div className="rounded-xl border border-slate-200 bg-white shadow-sm">
          <ErrorState
            message={error ?? 'The requested student could not be loaded.'}
            onRetry={reloadDetails}
          />
        </div>
      </PageContainer>
    );
  }

  const { student, courses, netPaidAmount, dueAmount } = details;

  const paymentColumns: DataTableColumn<Payment>[] = [
    {
      key: 'receipt',
      header: 'Receipt No.',
      render: (payment) => (
        <span className="font-mono text-[13px] font-medium text-slate-900">{payment.receiptNo}</span>
      ),
    },
    {
      key: 'date',
      header: 'Received (Dhaka)',
      render: (payment) => formatDhakaDateTime(payment.receivedAtUtc),
    },
    {
      key: 'amount',
      header: 'Amount',
      align: 'right',
      render: (payment) => (
        <span className="font-semibold text-slate-900">{formatTaka(payment.amount)}</span>
      ),
    },
    {
      key: 'status',
      header: 'Status',
      render: (payment) =>
        payment.isReversed ? (
          <span className="inline-flex rounded-full bg-rose-50 px-2 py-0.5 text-xs font-medium text-rose-700 ring-1 ring-rose-200">
            Reversed
          </span>
        ) : (
          <span className="inline-flex rounded-full bg-emerald-50 px-2 py-0.5 text-xs font-medium text-emerald-700 ring-1 ring-emerald-200">
            Posted
          </span>
        ),
    },
    {
      key: 'action',
      header: '',
      align: 'right',
      render: (payment) =>
        payment.isReversed ? (
          <span className="text-xs text-slate-400">
            {payment.reversal ? `Reversed ${formatDhakaDate(payment.reversal.reversedAtUtc)}` : ''}
          </span>
        ) : (
          <button
            type="button"
            onClick={() => openReversalForm(payment.id)}
            className="inline-flex items-center gap-1.5 rounded-lg border border-rose-200 bg-white px-2.5 py-1.5 text-xs font-medium text-rose-700 shadow-sm hover:bg-rose-50"
          >
            <RotateCcw className="h-3.5 w-3.5" aria-hidden="true" />
            Reverse
          </button>
        ),
    },
  ];

  return (
    <PageContainer title="Student details" description={student.name}>
      {backLink}

      {actionError ? (
        <p role="alert" className="rounded-xl border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-800">
          {actionError}
        </p>
      ) : null}

      {lastReceipt ? (
        <div role="status" className="flex flex-wrap items-center gap-3 rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-900">
          <CircleCheck className="h-5 w-5 text-emerald-600" aria-hidden="true" />
          <span>
            Payment recorded — receipt{' '}
            <span className="font-mono font-semibold">{lastReceipt.receiptNo}</span> for{' '}
            {formatTaka(lastReceipt.amount)}.
          </span>
          <button
            type="button"
            onClick={() => setLastReceipt(null)}
            className="ml-auto rounded-md p-1 text-emerald-700 hover:bg-emerald-100"
            aria-label="Dismiss receipt confirmation"
          >
            <X className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>
      ) : null}

      {/* Profile */}
      <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
        <div className="flex flex-wrap items-start gap-4">
          <span
            className="flex h-14 w-14 items-center justify-center rounded-2xl bg-indigo-600 text-lg font-bold text-white"
            aria-hidden="true"
          >
            {initials(student.name)}
          </span>
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-lg font-bold text-slate-900">{student.name}</h2>
              {student.discountPercent > 0 ? (
                <span className="inline-flex items-center gap-1 rounded-full bg-amber-50 px-2 py-0.5 text-xs font-medium text-amber-700 ring-1 ring-amber-200">
                  <BadgePercent className="h-3.5 w-3.5" aria-hidden="true" />
                  {formatDiscountPercent(student.discountPercent)} discount
                </span>
              ) : null}
            </div>
            <p className="mt-1 text-sm text-slate-500">
              {programName} · Admitted {formatDhakaDate(student.createdAtUtc)}
            </p>
          </div>
          <button
            type="button"
            onClick={openCollectForm}
            disabled={dueAmount <= 0}
            title={dueAmount <= 0 ? 'Nothing outstanding' : 'Collect a payment'}
            className="inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-50"
          >
            <Banknote className="h-4 w-4" aria-hidden="true" />
            Collect payment
          </button>
        </div>
        <dl className="mt-6 grid gap-x-6 gap-y-4 text-sm sm:grid-cols-3">
          <div>
            <dt className="flex items-center gap-1 text-xs font-medium uppercase tracking-wide text-slate-400">
              <Phone className="h-3.5 w-3.5" aria-hidden="true" /> Mobile
            </dt>
            <dd className="mt-1 font-medium text-slate-800">{student.mobile}</dd>
          </div>
          <div>
            <dt className="text-xs font-medium uppercase tracking-wide text-slate-400">Program</dt>
            <dd className="mt-1 font-medium text-slate-800">{programName}</dd>
          </div>
          <div>
            <dt className="text-xs font-medium uppercase tracking-wide text-slate-400">Courses</dt>
            <dd className="mt-1 font-medium text-slate-800">{courses.length} enrolled</dd>
          </div>
        </dl>
      </section>

      {/* Server-computed money state */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <StatCard title="Total fees" value={formatTaka(student.totalFee)} subtitle="Snapshotted charges" icon={ReceiptText} tone="sky" />
        <StatCard title="Discount" value={formatTaka(student.totalDiscount)} subtitle={formatDiscountPercent(student.discountPercent)} icon={BadgePercent} tone="amber" />
        <StatCard title="Total payable" value={formatTaka(student.totalPayable)} subtitle="Stored at admission" icon={Wallet} tone="indigo" />
        <StatCard title="Net paid" value={formatTaka(netPaidAmount)} subtitle="Payments minus reversals" icon={Banknote} tone="emerald" />
        <StatCard
          title="Due"
          value={formatTaka(dueAmount)}
          subtitle={dueAmount > 0 ? 'Calculated by the server' : dueAmount < 0 ? 'Credit balance' : 'Paid in full'}
          icon={Wallet}
          tone={dueAmount > 0 ? 'rose' : 'emerald'}
        />
      </div>

      <InfoBanner>
        Payments are permanent ledger entries: they are never edited or deleted.
        Mistakes are corrected with a full reversal, shown as “Reversed” below.
        Amounts are validated against the outstanding due by the server under lock.
      </InfoBanner>

      {collectOpen ? (
        <form
          onSubmit={(event) => void handleCollectPayment(event)}
          noValidate
          className="rounded-xl border border-indigo-100 bg-indigo-50/50 p-5 shadow-sm"
        >
          <h3 className="flex items-center gap-2 text-sm font-semibold text-slate-900">
            <Banknote className="h-4 w-4 text-indigo-600" aria-hidden="true" />
            Collect payment — outstanding due {formatTaka(dueAmount)}
          </h3>
          <div className="mt-3 max-w-xs">
            <FormField label="Amount (Taka)" htmlFor="collect-amount" required error={collectErrors.amount}>
              <input
                id="collect-amount"
                type="text"
                inputMode="numeric"
                value={collectAmount}
                onChange={(event) => setCollectAmount(event.target.value)}
                placeholder="e.g. 2500"
                className={inputClassName(collectErrors.amount)}
              />
            </FormField>
          </div>
          <div className="mt-3 flex gap-2">
            <button
              type="submit"
              disabled={collecting}
              className="inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60"
            >
              <Banknote className="h-4 w-4" aria-hidden="true" />
              {collecting ? 'Recording…' : 'Record payment'}
            </button>
            <button
              type="button"
              onClick={() => setCollectOpen(false)}
              className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700"
            >
              Cancel
            </button>
          </div>
          <p className="mt-2 text-xs text-slate-500">
            The server assigns the next gapless receipt number for this branch and
            validates the amount against the due. Retrying this same submission is
            safe (idempotency key).
          </p>
        </form>
      ) : null}

      {paymentsError ? (
        <p role="alert" className="text-sm text-rose-600">
          Could not load payment history: {paymentsError}{' '}
          <button type="button" onClick={reloadPayments} className="font-semibold underline">
            Retry
          </button>
        </p>
      ) : null}

      <section aria-labelledby="student-courses">
        <h2 id="student-courses" className="mb-3 text-base font-semibold text-slate-900">
          Enrolled courses (snapshotted at admission)
        </h2>
        <DataTable
          columns={[
            {
              key: 'course',
              header: 'Course',
              render: (sc) => <span className="font-medium text-slate-900">{sc.courseName}</span>,
            },
            { key: 'fee', header: 'Fee', align: 'right', render: (sc) => formatTaka(sc.feeAmount) },
            {
              key: 'discount',
              header: 'Discount',
              align: 'right',
              render: (sc) => <span className="text-amber-700">−{formatTaka(sc.discountAmount)}</span>,
            },
            {
              key: 'payable',
              header: 'Payable',
              align: 'right',
              render: (sc) => <span className="font-semibold text-slate-900">{formatTaka(sc.payableAmount)}</span>,
            },
          ]}
          rows={courses}
          rowKey={(sc) => sc.id}
          emptyTitle="No courses"
          emptyDescription="This student has no snapshotted courses."
        />
      </section>

      <section aria-labelledby="student-payments">
        <h2 id="student-payments" className="mb-3 text-base font-semibold text-slate-900">
          Payment history
        </h2>
        <DataTable
          columns={paymentColumns}
          rows={payments}
          rowKey={(payment) => payment.id}
          loading={paymentsLoading}
          emptyTitle="No payments yet"
          emptyDescription="Recorded receipts for this student will appear here."
        />

        {reversingPaymentId && payments.some((p) => p.id === reversingPaymentId) ? (
          <form
            onSubmit={(event) => {
              const payment = payments.find((p) => p.id === reversingPaymentId);
              if (payment) void handleReversePayment(event, payment);
            }}
            noValidate
            className="mt-3 rounded-xl border border-rose-200 bg-rose-50/60 p-4"
          >
            <h3 className="flex items-center gap-2 text-sm font-semibold text-rose-900">
              <RotateCcw className="h-4 w-4" aria-hidden="true" />
              Reverse this payment (full amount)
            </h3>
            <p className="mt-1 text-xs text-rose-800">
              A reversal record is created; the original payment stays unchanged in
              the ledger and is excluded from the due calculation.
            </p>
            <div className="mt-3 max-w-md">
              <FormField label="Reason" htmlFor="reversal-reason" required error={reversalErrors.reason}>
                <input
                  id="reversal-reason"
                  type="text"
                  value={reversalReason}
                  onChange={(event) => setReversalReason(event.target.value)}
                  placeholder="e.g. Wrong amount entered"
                  className={inputClassName(reversalErrors.reason)}
                />
              </FormField>
            </div>
            <div className="mt-3 flex gap-2">
              <button
                type="submit"
                disabled={reversing}
                className="rounded-lg bg-rose-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-rose-500 disabled:cursor-not-allowed disabled:opacity-60"
              >
                {reversing ? 'Reversing…' : 'Confirm reversal'}
              </button>
              <button
                type="button"
                onClick={() => setReversingPaymentId(null)}
                className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700"
              >
                Cancel
              </button>
            </div>
          </form>
        ) : null}
      </section>
    </PageContainer>
  );
}
