import { useCallback, useMemo, useState, type FormEvent } from 'react';
import {
  ArrowLeft,
  BadgePercent,
  Banknote,
  CalendarDays,
  CircleCheck,
  Mail,
  Phone,
  Plus,
  ReceiptText,
  RotateCcw,
  Wallet,
  X,
} from 'lucide-react';
import { Link, useParams } from 'react-router-dom';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import {
  addEnrollmentCourse,
  cancelEnrollment,
  createPayment,
  getCourses,
  getStudentDetails,
  listPaymentsByEnrollment,
  reversePayment,
} from '../api/services';
import type { Course, Enrollment, Payment, PaymentMethod } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { inputClassName } from '../components/formClasses';
import { PageContainer } from '../components/PageContainer';
import { ErrorState, InfoBanner } from '../components/StateViews';
import { StatCard } from '../components/StatCard';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatDhakaDate, formatDhakaDateTime } from '../utils/dhakaTime';
import { formatDiscountPercent, formatTaka, parseTakaInput } from '../utils/money';

const PAYMENT_METHODS: Array<{ value: PaymentMethod; label: string }> = [
  { value: 'Cash', label: 'Cash' },
  { value: 'BankTransfer', label: 'Bank Transfer' },
  { value: 'MobileBanking', label: 'Mobile Banking' },
  { value: 'Card', label: 'Card' },
  { value: 'Other', label: 'Other' },
];

function methodLabel(method: PaymentMethod): string {
  return PAYMENT_METHODS.find((m) => m.value === method)?.label ?? method;
}

function initials(name: string): string {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0]?.toUpperCase() ?? '')
    .join('');
}

interface CollectFormState {
  amount: string;
  method: PaymentMethod;
  receivedBy: string;
  notes: string;
}

const INITIAL_COLLECT_FORM: CollectFormState = {
  amount: '',
  method: 'Cash',
  receivedBy: 'Admin Office',
  notes: '',
};

export function StudentDetails() {
  const { id } = useParams<{ id: string }>();

  const fetchDetails = useCallback(async () => getStudentDetails(id ?? ''), [id]);
  const { data: details, loading, error, reload: reloadDetails } = useAsyncData(fetchDetails);

  const branchId = details?.student.branchId;
  const fetchCourses = useCallback(async (): Promise<Course[]> => {
    if (!branchId) return [];
    return (await getCourses({ branchId, pageSize: 100 })).items;
  }, [branchId]);
  const { data: coursesData } = useAsyncData(fetchCourses);
  const courseById = useMemo(() => {
    const map = new Map<string, Course>();
    for (const course of coursesData ?? []) map.set(course.id, course);
    return map;
  }, [coursesData]);

  const enrollmentIdsKey = useMemo(
    () => (details?.enrollments ?? []).map((e) => e.id).join(','),
    [details],
  );
  const enrollmentIds = useMemo(
    () => (enrollmentIdsKey ? enrollmentIdsKey.split(',') : []),
    [enrollmentIdsKey],
  );
  const fetchPayments = useCallback(async (): Promise<Payment[]> => {
    const perEnrollment = await Promise.all(
      enrollmentIds.map((enrollmentId) => listPaymentsByEnrollment(enrollmentId)),
    );
    return perEnrollment.flat().sort((a, b) => b.paidAtUtc.localeCompare(a.paidAtUtc));
  }, [enrollmentIds]);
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

  // --- Collect-payment form state (one enrollment at a time) ---
  const [collectForEnrollmentId, setCollectForEnrollmentId] = useState<string | null>(null);
  const [collectForm, setCollectForm] = useState<CollectFormState>(INITIAL_COLLECT_FORM);
  const [collectErrors, setCollectErrors] = useState<Record<string, string>>({});
  const [collecting, setCollecting] = useState(false);
  const [lastReceipt, setLastReceipt] = useState<Payment | null>(null);

  // --- Reversal form state ---
  const [reversingPaymentId, setReversingPaymentId] = useState<string | null>(null);
  const [reversalReason, setReversalReason] = useState('');
  const [reversalBy, setReversalBy] = useState('Admin Office');
  const [reversalErrors, setReversalErrors] = useState<Record<string, string>>({});
  const [reversing, setReversing] = useState(false);

  // --- Add-course / cancel state ---
  const [addCourseFor, setAddCourseFor] = useState<string | null>(null);
  const [addCourseId, setAddCourseId] = useState('');
  const [addCourseBusy, setAddCourseBusy] = useState(false);
  const [confirmCancelId, setConfirmCancelId] = useState<string | null>(null);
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

  const handleCollectPayment = async (event: FormEvent<HTMLFormElement>, enrollment: Enrollment) => {
    event.preventDefault();
    if (collecting) return;

    const errors: Record<string, string> = {};
    const amount = parseTakaInput(collectForm.amount);
    if (amount === null || amount <= 0) errors.amount = 'Enter a whole-Taka amount greater than zero.';
    if (!collectForm.receivedBy.trim()) errors.receivedBy = 'Received-by is required.';
    setCollectErrors(errors);
    if (errors.amount || errors.receivedBy || amount === null) return;

    setCollecting(true);
    try {
      const payment = await createPayment({
        enrollmentId: enrollment.id,
        branchId: enrollment.branchId,
        amount,
        method: collectForm.method,
        receivedBy: collectForm.receivedBy.trim(),
        notes: collectForm.notes.trim() || null,
      });
      setLastReceipt(payment);
      setCollectForm(INITIAL_COLLECT_FORM);
      setCollectForEnrollmentId(null);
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

  const handleReversePayment = async (event: FormEvent<HTMLFormElement>, payment: Payment) => {
    event.preventDefault();
    if (reversing) return;

    const errors: Record<string, string> = {};
    if (!reversalReason.trim()) errors.reason = 'A reason is required.';
    if (!reversalBy.trim()) errors.reversedBy = 'Reversed-by is required.';
    setReversalErrors(errors);
    if (errors.reason || errors.reversedBy) return;

    setReversing(true);
    setActionError(null);
    try {
      await reversePayment(payment.id, {
        reason: reversalReason.trim(),
        reversedBy: reversalBy.trim(),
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

  const handleAddCourse = async (event: FormEvent<HTMLFormElement>, enrollment: Enrollment) => {
    event.preventDefault();
    if (addCourseBusy || !addCourseId) return;
    setAddCourseBusy(true);
    setActionError(null);
    try {
      await addEnrollmentCourse(enrollment.id, addCourseId);
      setAddCourseFor(null);
      setAddCourseId('');
      reloadAll();
    } catch (submitError) {
      setActionError(getUserMessage(submitError));
    } finally {
      setAddCourseBusy(false);
    }
  };

  const handleCancelEnrollment = async (enrollment: Enrollment) => {
    setActionError(null);
    try {
      await cancelEnrollment(enrollment.id);
      setConfirmCancelId(null);
      reloadAll();
    } catch (submitError) {
      setActionError(getUserMessage(submitError));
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

  const { student, enrollments } = details;

  const paymentColumns: DataTableColumn<Payment>[] = [
    {
      key: 'receipt',
      header: 'Receipt No.',
      render: (payment) => (
        <span className="font-mono text-[13px] font-medium text-slate-900">
          #{payment.receiptNumber}
        </span>
      ),
    },
    {
      key: 'date',
      header: 'Paid on (Dhaka)',
      render: (payment) => formatDhakaDateTime(payment.paidAtUtc),
    },
    { key: 'method', header: 'Method', render: (payment) => methodLabel(payment.method) },
    { key: 'receivedBy', header: 'Received by', render: (payment) => payment.receivedBy },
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
            {payment.reversal
              ? `${payment.reversal.reversedBy} · ${formatDhakaDate(payment.reversal.reversedAtUtc)}`
              : ''}
          </span>
        ) : (
          <button
            type="button"
            onClick={() => {
              setReversingPaymentId(payment.id);
              setActionError(null);
            }}
            className="inline-flex items-center gap-1.5 rounded-lg border border-rose-200 bg-white px-2.5 py-1.5 text-xs font-medium text-rose-700 shadow-sm hover:bg-rose-50"
          >
            <RotateCcw className="h-3.5 w-3.5" aria-hidden="true" />
            Reverse
          </button>
        ),
    },
  ];

  return (
    <PageContainer title="Student details" description={student.fullName}>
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
            Payment recorded — receipt <span className="font-mono font-semibold">#{lastReceipt.receiptNumber}</span>{' '}
            for {formatTaka(lastReceipt.amount)} ({methodLabel(lastReceipt.method)}), received by{' '}
            {lastReceipt.receivedBy}.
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
            {initials(student.fullName)}
          </span>
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-lg font-bold text-slate-900">{student.fullName}</h2>
              <span
                className={`inline-flex rounded-full px-2 py-0.5 text-xs font-medium ring-1 ${
                  student.isActive
                    ? 'bg-emerald-50 text-emerald-700 ring-emerald-200'
                    : 'bg-slate-100 text-slate-500 ring-slate-200'
                }`}
              >
                {student.isActive ? 'Active' : 'Inactive'}
              </span>
              {student.studentCode ? (
                <span className="font-mono text-sm text-slate-500">{student.studentCode}</span>
              ) : null}
            </div>
          </div>
        </div>
        <dl className="mt-6 grid gap-x-6 gap-y-4 text-sm sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <dt className="flex items-center gap-1 text-xs font-medium uppercase tracking-wide text-slate-400">
              <Phone className="h-3.5 w-3.5" aria-hidden="true" /> Phone
            </dt>
            <dd className="mt-1 font-medium text-slate-800">{student.phone ?? '—'}</dd>
          </div>
          <div>
            <dt className="flex items-center gap-1 text-xs font-medium uppercase tracking-wide text-slate-400">
              <Mail className="h-3.5 w-3.5" aria-hidden="true" /> Email
            </dt>
            <dd className="mt-1 font-medium text-slate-800">{student.email ?? '—'}</dd>
          </div>
          <div>
            <dt className="flex items-center gap-1 text-xs font-medium uppercase tracking-wide text-slate-400">
              <CalendarDays className="h-3.5 w-3.5" aria-hidden="true" /> Student since
            </dt>
            <dd className="mt-1 font-medium text-slate-800">{formatDhakaDate(student.createdAtUtc)}</dd>
          </div>
          <div>
            <dt className="text-xs font-medium uppercase tracking-wide text-slate-400">Enrollments</dt>
            <dd className="mt-1 font-medium text-slate-800">{enrollments.length}</dd>
          </div>
        </dl>
      </section>

      <InfoBanner>
        Payments are permanent ledger entries: they are never edited or deleted.
        Mistakes are corrected with a full reversal, shown as “Reversed” below.
        Balances come from the server.
      </InfoBanner>

      {paymentsError ? (
        <p role="alert" className="text-sm text-rose-600">
          Could not load payment history: {paymentsError}{' '}
          <button type="button" onClick={reloadPayments} className="font-semibold underline">
            Retry
          </button>
        </p>
      ) : null}

      {enrollments.length === 0 ? (
        <div className="rounded-xl border border-slate-200 bg-white p-6 text-sm text-slate-500 shadow-sm">
          This student has no enrollments yet.
        </div>
      ) : (
        enrollments.map((enrollment) => {
          const enrollmentPayments = payments.filter((p) => p.enrollmentId === enrollment.id);
          const availableCourses = (coursesData ?? []).filter(
            (course) => !enrollment.courses.some((ec) => ec.courseId === course.id),
          );
          const outstanding = enrollment.outstandingAmount;

          return (
            <section
              key={enrollment.id}
              aria-label={`Enrollment ${enrollment.id}`}
              className="space-y-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
            >
              <div className="flex flex-wrap items-center gap-2">
                <h3 className="text-base font-semibold text-slate-900">
                  Enrollment · {formatDhakaDate(enrollment.enrolledAtUtc)}
                </h3>
                <span
                  className={`inline-flex rounded-full px-2 py-0.5 text-xs font-medium ring-1 ${
                    enrollment.status === 'Active'
                      ? 'bg-emerald-50 text-emerald-700 ring-emerald-200'
                      : 'bg-rose-50 text-rose-700 ring-rose-200'
                  }`}
                >
                  {enrollment.status}
                </span>
                {enrollment.discountPercent > 0 ? (
                  <span className="inline-flex items-center gap-1 rounded-full bg-amber-50 px-2 py-0.5 text-xs font-medium text-amber-700 ring-1 ring-amber-200">
                    <BadgePercent className="h-3.5 w-3.5" aria-hidden="true" />
                    {formatDiscountPercent(enrollment.discountPercent)} discount
                  </span>
                ) : null}
                <span className="ml-auto flex flex-wrap gap-2">
                  {enrollment.status === 'Active' ? (
                    <>
                      <button
                        type="button"
                        onClick={() => {
                          setCollectForEnrollmentId(
                            collectForEnrollmentId === enrollment.id ? null : enrollment.id,
                          );
                          setActionError(null);
                        }}
                        className="inline-flex items-center gap-1.5 rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-medium text-white shadow-sm hover:bg-indigo-500"
                      >
                        <Banknote className="h-3.5 w-3.5" aria-hidden="true" />
                        Collect payment
                      </button>
                      <button
                        type="button"
                        onClick={() => setAddCourseFor(addCourseFor === enrollment.id ? null : enrollment.id)}
                        className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 shadow-sm hover:bg-slate-50"
                      >
                        <Plus className="h-3.5 w-3.5" aria-hidden="true" />
                        Add course
                      </button>
                      {confirmCancelId === enrollment.id ? (
                        <>
                          <span className="text-xs font-medium text-rose-700">Cancel this enrollment?</span>
                          <button
                            type="button"
                            onClick={() => void handleCancelEnrollment(enrollment)}
                            className="rounded-lg bg-rose-600 px-2.5 py-1.5 text-xs font-medium text-white hover:bg-rose-500"
                          >
                            Confirm cancel
                          </button>
                          <button
                            type="button"
                            onClick={() => setConfirmCancelId(null)}
                            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700"
                          >
                            Keep
                          </button>
                        </>
                      ) : (
                        <button
                          type="button"
                          onClick={() => setConfirmCancelId(enrollment.id)}
                          className="rounded-lg border border-rose-200 bg-white px-3 py-1.5 text-xs font-medium text-rose-700 shadow-sm hover:bg-rose-50"
                        >
                          Cancel enrollment
                        </button>
                      )}
                    </>
                  ) : null}
                </span>
              </div>

              <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
                <StatCard title="Total fees" value={formatTaka(enrollment.totalFeeAmount)} subtitle="Snapshotted charges" icon={ReceiptText} tone="sky" />
                <StatCard title="Discount" value={formatTaka(enrollment.discountAmount)} subtitle={formatDiscountPercent(enrollment.discountPercent)} icon={BadgePercent} tone="amber" />
                <StatCard title="Payable" value={formatTaka(enrollment.payableAmount)} subtitle="After discount (server)" icon={Wallet} tone="indigo" />
                <StatCard
                  title="Net paid"
                  value={enrollment.netPaidAmount === null ? '—' : formatTaka(enrollment.netPaidAmount)}
                  subtitle="Payments minus reversals"
                  icon={Banknote}
                  tone="emerald"
                />
                <StatCard
                  title="Outstanding"
                  value={outstanding === null ? '—' : formatTaka(outstanding)}
                  subtitle={outstanding === null ? 'Server figure unavailable' : outstanding > 0 ? 'Still due' : outstanding < 0 ? 'Credit balance' : 'Paid in full'}
                  icon={Wallet}
                  tone={outstanding !== null && outstanding > 0 ? 'rose' : 'emerald'}
                />
              </div>

              {/* Collect payment form */}
              {collectForEnrollmentId === enrollment.id ? (
                <form
                  onSubmit={(event) => void handleCollectPayment(event, enrollment)}
                  noValidate
                  className="rounded-xl border border-indigo-100 bg-indigo-50/50 p-4"
                >
                  <h4 className="text-sm font-semibold text-slate-900">Collect payment</h4>
                  <div className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                    <FormField label="Amount (Taka)" htmlFor={`amount-${enrollment.id}`} required error={collectErrors.amount}>
                      <input
                        id={`amount-${enrollment.id}`}
                        type="text"
                        inputMode="numeric"
                        value={collectForm.amount}
                        onChange={(event) =>
                          setCollectForm((current) => ({ ...current, amount: event.target.value }))
                        }
                        placeholder="e.g. 2500"
                        className={inputClassName(collectErrors.amount)}
                      />
                    </FormField>
                    <FormField label="Method" htmlFor={`method-${enrollment.id}`} required error={collectErrors.method}>
                      <select
                        id={`method-${enrollment.id}`}
                        value={collectForm.method}
                        onChange={(event) =>
                          setCollectForm((current) => ({
                            ...current,
                            method: event.target.value as PaymentMethod,
                          }))
                        }
                        className={inputClassName(collectErrors.method)}
                      >
                        {PAYMENT_METHODS.map((method) => (
                          <option key={method.value} value={method.value}>
                            {method.label}
                          </option>
                        ))}
                      </select>
                    </FormField>
                    <FormField label="Received by" htmlFor={`received-${enrollment.id}`} required error={collectErrors.receivedBy}>
                      <input
                        id={`received-${enrollment.id}`}
                        type="text"
                        value={collectForm.receivedBy}
                        onChange={(event) =>
                          setCollectForm((current) => ({ ...current, receivedBy: event.target.value }))
                        }
                        className={inputClassName(collectErrors.receivedBy)}
                      />
                    </FormField>
                    <FormField label="Notes (optional)" htmlFor={`notes-${enrollment.id}`} error={collectErrors.notes}>
                      <input
                        id={`notes-${enrollment.id}`}
                        type="text"
                        value={collectForm.notes}
                        onChange={(event) =>
                          setCollectForm((current) => ({ ...current, notes: event.target.value }))
                        }
                        className={inputClassName(collectErrors.notes)}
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
                      onClick={() => setCollectForEnrollmentId(null)}
                      className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700"
                    >
                      Cancel
                    </button>
                  </div>
                  <p className="mt-2 text-xs text-slate-500">
                    The server assigns the next gapless receipt number for this branch.
                  </p>
                </form>
              ) : null}

              {/* Add course form */}
              {addCourseFor === enrollment.id ? (
                <form
                  onSubmit={(event) => void handleAddCourse(event, enrollment)}
                  className="rounded-xl border border-slate-200 bg-slate-50 p-4"
                >
                  <h4 className="flex items-center gap-2 text-sm font-semibold text-slate-900">
                    <Plus className="h-4 w-4 text-indigo-600" aria-hidden="true" />
                    Add a course (fee snapshotted by the server)
                  </h4>
                  {availableCourses.length === 0 ? (
                    <p className="mt-2 text-sm text-slate-500">
                      No other active courses are available in this branch.
                    </p>
                  ) : (
                    <div className="mt-3 flex flex-wrap items-end gap-2">
                      <div className="min-w-64 flex-1">
                        <FormField label="Course" htmlFor={`add-course-${enrollment.id}`} required>
                          <select
                            id={`add-course-${enrollment.id}`}
                            value={addCourseId}
                            onChange={(event) => setAddCourseId(event.target.value)}
                            className={inputClassName()}
                          >
                            <option value="">Select a course…</option>
                            {availableCourses.map((course) => (
                              <option key={course.id} value={course.id}>
                                {course.name} ({course.code}) — {formatTaka(course.feeAmount)}
                              </option>
                            ))}
                          </select>
                        </FormField>
                      </div>
                      <button
                        type="submit"
                        disabled={addCourseBusy || !addCourseId}
                        className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60"
                      >
                        {addCourseBusy ? 'Adding…' : 'Add course'}
                      </button>
                      <button
                        type="button"
                        onClick={() => setAddCourseFor(null)}
                        className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700"
                      >
                        Cancel
                      </button>
                    </div>
                  )}
                </form>
              ) : null}

              {/* Enrolled courses with snapshots */}
              <div>
                <h4 className="mb-2 text-sm font-semibold text-slate-900">Enrolled courses</h4>
                <DataTable
                  columns={[
                    {
                      key: 'course',
                      header: 'Course',
                      render: (ec) => {
                        const course = courseById.get(ec.courseId);
                        return course ? (
                          <span>
                            <span className="block font-medium text-slate-900">{course.name}</span>
                            <span className="block text-xs text-slate-500">{course.code}</span>
                          </span>
                        ) : (
                          <span className="font-mono text-xs text-slate-500">{ec.courseId}</span>
                        );
                      },
                    },
                    {
                      key: 'fee',
                      header: 'Snapshotted fee',
                      align: 'right',
                      render: (ec) => (
                        <span className="font-semibold text-slate-900">{formatTaka(ec.feeAmount)}</span>
                      ),
                    },
                  ]}
                  rows={enrollment.courses}
                  rowKey={(ec) => ec.id}
                  emptyTitle="No courses on this enrollment"
                />
              </div>

              {/* Payment history */}
              <div>
                <h4 className="mb-2 text-sm font-semibold text-slate-900">Payment history</h4>
                <DataTable
                  columns={paymentColumns}
                  rows={enrollmentPayments}
                  rowKey={(payment) => payment.id}
                  loading={paymentsLoading}
                  emptyTitle="No payments yet"
                  emptyDescription="Recorded receipts for this enrollment will appear here."
                />

                {reversingPaymentId && enrollmentPayments.some((p) => p.id === reversingPaymentId) ? (
                  <form
                    onSubmit={(event) => {
                      const payment = enrollmentPayments.find((p) => p.id === reversingPaymentId);
                      if (payment) void handleReversePayment(event, payment);
                    }}
                    noValidate
                    className="mt-3 rounded-xl border border-rose-200 bg-rose-50/60 p-4"
                  >
                    <h5 className="flex items-center gap-2 text-sm font-semibold text-rose-900">
                      <RotateCcw className="h-4 w-4" aria-hidden="true" />
                      Reverse this payment (full amount)
                    </h5>
                    <p className="mt-1 text-xs text-rose-800">
                      A reversal record is created; the original payment stays unchanged in the
                      ledger and is excluded from balances.
                    </p>
                    <div className="mt-3 grid gap-3 sm:grid-cols-2">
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
                      <FormField label="Reversed by" htmlFor="reversal-by" required error={reversalErrors.reversedBy}>
                        <input
                          id="reversal-by"
                          type="text"
                          value={reversalBy}
                          onChange={(event) => setReversalBy(event.target.value)}
                          className={inputClassName(reversalErrors.reversedBy)}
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
              </div>
            </section>
          );
        })
      )}
    </PageContainer>
  );
}
