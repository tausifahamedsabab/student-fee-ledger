import { useCallback, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { getDailyCollection } from '../api/services';
import type { DailyReversal, Payment } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { MSIcon } from '../components/MSIcon';
import { PageContainer } from '../components/PageContainer';
import { ReportTabs } from '../components/ReportTabs';
import { ErrorState, NoBranchEmptyState } from '../components/StateViews';
import { inputClassName, PRIMARY_BUTTON_CLASSES } from '../components/formClasses';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import {
  dhakaDateInputToStartOfDayUtc,
  formatDhaka,
  formatDhakaDate,
  isValidDateInputValue,
  todayInDhaka,
} from '../utils/dhakaTime';
import { formatTaka } from '../utils/money';

function shortId(id: string): string {
  return id.length > 8 ? `${id.slice(0, 8)}…` : id;
}

export function DailyCollection() {
  const { branches, selectedBranch, selectedBranchId, selectBranch } = useBranch();
  const [dateInput, setDateInput] = useState<string>(() => todayInDhaka());
  const dateValid = isValidDateInputValue(dateInput);
  const dateError = dateValid ? undefined : 'Choose a valid date.';

  const fetchReport = useCallback(async () => {
    if (!selectedBranchId || !isValidDateInputValue(dateInput)) return null;
    return getDailyCollection(selectedBranchId, dateInput);
  }, [selectedBranchId, dateInput]);

  const { data: report, loading, error, reload } = useAsyncData(fetchReport);

  if (!selectedBranch) {
    return (
      <PageContainer title="Daily Collection" description="Branch-wise collection for cash reconciliation. Days follow Bangladesh time (BST).">
        <ReportTabs active="daily" />
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  const paymentColumns: DataTableColumn<Payment>[] = [
    {
      key: 'receipt',
      header: 'Receipt No',
      render: (payment) => (
        <span className="font-mono text-mono-sm tabular-nums text-on-surface">{payment.receiptNo}</span>
      ),
    },
    {
      key: 'student',
      header: 'Student',
      render: (payment) => (
        <Link
          to={`/students/${payment.studentId}`}
          title={payment.studentId}
          className="font-mono text-mono-sm tabular-nums text-primary hover:underline"
        >
          {shortId(payment.studentId)}
        </Link>
      ),
    },
    {
      key: 'received',
      header: 'Received at (BST)',
      render: (payment) => (
        <span className="font-mono text-mono-sm tabular-nums text-on-surface-variant">
          {formatDhaka(payment.receivedAtUtc)}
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
            Posted
          </span>
        ),
    },
    {
      key: 'amount',
      header: 'Amount',
      align: 'right',
      render: (payment) => (
        <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(payment.amount)}</span>
      ),
    },
  ];

  const reversalColumns: DataTableColumn<DailyReversal>[] = [
    {
      key: 'receipt',
      header: 'Receipt No',
      render: (reversal) => (
        <span className="font-mono text-mono-sm tabular-nums text-reversed">{reversal.receiptNo}</span>
      ),
    },
    {
      key: 'student',
      header: 'Student',
      render: (reversal) => (
        <Link
          to={`/students/${reversal.studentId}`}
          className="font-title text-title-sm text-primary hover:underline"
        >
          {reversal.studentName}
        </Link>
      ),
    },
    {
      key: 'amount',
      header: 'Amount',
      align: 'right',
      render: (reversal) => (
        <span className="font-mono text-mono-md tabular-nums text-error line-through">
          −{formatTaka(reversal.amount)}
        </span>
      ),
    },
    {
      key: 'reversedAt',
      header: 'Reversed at (BST)',
      render: (reversal) => (
        <span className="font-mono text-mono-sm tabular-nums text-on-surface-variant">
          {formatDhaka(reversal.reversedAtUtc)}
        </span>
      ),
    },
    {
      key: 'reason',
      header: 'Reason',
      render: (reversal) => (
        <span className="font-body text-body-sm text-on-surface-variant">{reversal.reason}</span>
      ),
    },
  ];

  const receiptCount = report?.receiptCount ?? report?.payments.length ?? 0;
  const reversedCount = report?.reversedCount ?? report?.reversals.length ?? 0;
  const totalReversedAmount = report?.totalReversedAmount ?? report?.reversedAmount ?? 0;
  const humanDate = dateValid ? formatDhakaDate(dhakaDateInputToStartOfDayUtc(dateInput)) : '';

  const handleViewReport = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    reload();
  };

  return (
    <PageContainer
      title="Daily Collection"
      description="Branch-wise collection for cash reconciliation. Days follow Bangladesh time (BST)."
    >
      <ReportTabs active="daily" />

      {/* Filter card */}
      <section className="rounded-xl border border-outline-variant bg-surface-container-lowest p-4">
        <form onSubmit={handleViewReport} className="flex flex-wrap items-end gap-4">
          <div className="flex min-w-[220px] flex-1 flex-col gap-1 sm:flex-none">
            <label htmlFor="report-branch" className="font-label text-label-md text-on-surface">
              Branch
            </label>
            <select
              id="report-branch"
              value={selectedBranchId ?? ''}
              disabled={branches.length === 0}
              onChange={(event) => selectBranch(event.target.value)}
              className={inputClassName()}
            >
              {branches.map((branch) => (
                <option key={branch.id} value={branch.id}>
                  {branch.name}
                </option>
              ))}
            </select>
          </div>
          <div className="flex min-w-[200px] flex-col gap-1">
            <label htmlFor="collection-date" className="font-label text-label-md text-on-surface">
              Date (BST)
            </label>
            <div className="flex items-center gap-2">
              <input
                id="collection-date"
                type="date"
                value={dateInput}
                max={todayInDhaka()}
                onChange={(event) => setDateInput(event.target.value)}
                className={`${inputClassName(dateError)} font-mono tabular-nums`}
              />
              {humanDate ? (
                <span className="whitespace-nowrap font-mono text-mono-sm tabular-nums text-on-surface-variant">
                  {humanDate}
                </span>
              ) : null}
            </div>
            {dateError ? (
              <p role="alert" className="font-body text-body-sm text-error">
                {dateError}
              </p>
            ) : null}
          </div>
          <button type="submit" disabled={loading} className={PRIMARY_BUTTON_CLASSES}>
            <MSIcon name="receipt_long" className="text-[18px]" />
            View report
          </button>
        </form>
      </section>

      {error ? (
        <div className="rounded-xl border border-outline-variant bg-surface-container-lowest">
          <ErrorState message={error} onRetry={reload} />
        </div>
      ) : (
        <>
          {/* Summary cards (server-computed totals only) */}
          <section className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4" aria-label="Daily collection summary">
            <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
              <span className="font-label text-label-md text-on-surface-variant">Total Collected</span>
              <span className="font-mono text-display-sm tabular-nums text-on-surface">
                {loading && !report ? '…' : formatTaka(report?.totalCollectedAmount ?? 0)}
              </span>
              <span className="font-body text-body-sm text-on-surface-variant">
                Gross received on this date · {selectedBranch.code}
              </span>
            </div>
            <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
              <span className="font-label text-label-md text-on-surface-variant">Total Reversed</span>
              <span className="font-mono text-display-sm tabular-nums text-error">
                {loading && !report ? '…' : totalReversedAmount > 0 ? `−${formatTaka(totalReversedAmount)}` : formatTaka(0)}
              </span>
              <span className="font-body text-body-sm text-on-surface-variant">
                {reversedCount} reversal{reversedCount === 1 ? '' : 's'} made on this date
              </span>
            </div>
            <div className="flex h-full flex-col justify-between gap-1 rounded-xl border-2 border-primary bg-secondary-container/35 p-6">
              <div className="flex items-center justify-between gap-2">
                <span className="font-label text-label-md text-primary">Net Collection</span>
                <MSIcon name="account_balance" className="text-[18px] text-primary" />
              </div>
              <span className="font-mono text-display-sm tabular-nums text-primary">
                {loading && !report ? '…' : formatTaka(report?.netAmount ?? 0)}
              </span>
              <span className="font-body text-body-sm text-on-surface-variant">Collected − reversed</span>
            </div>
            <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
              <span className="font-label text-label-md text-on-surface-variant">Number of receipts</span>
              <span className="font-mono text-display-sm tabular-nums text-on-surface">
                {loading && !report ? '…' : String(receiptCount)}
              </span>
              <span className="font-body text-body-sm text-on-surface-variant">
                {report ? `${report.postedCount} posted` : 'Payments received on this date'}
              </span>
            </div>
          </section>

          <section aria-labelledby="payments-received-heading" className="flex flex-col gap-3">
            <h2 id="payments-received-heading" className="font-headline text-title-lg text-on-surface">
              Payments received on this day
            </h2>
            <DataTable
              columns={paymentColumns}
              rows={report?.payments ?? []}
              rowKey={(payment) => payment.id}
              caption={`Payments collected on ${dateInput}`}
              loading={loading}
              emptyTitle="No collections on this day"
              emptyDescription="Try another date, or switch branch from the header."
            />
          </section>

          <section aria-labelledby="reversals-made-heading" className="flex flex-col gap-3">
            <h2 id="reversals-made-heading" className="font-headline text-title-lg text-on-surface">
              Reversals made on this day
            </h2>
            <DataTable
              columns={reversalColumns}
              rows={report?.reversals ?? []}
              rowKey={(reversal) => reversal.reversalId}
              caption={`Reversals made on ${dateInput}`}
              loading={loading}
              emptyTitle="No reversals on this day"
              emptyDescription="No payment was reversed on this date for this branch."
            />
            <p className="px-1 font-body text-body-sm text-on-surface-variant">
              Reversals are counted on the day they were reversed, in the branch of the original payment.
            </p>
          </section>
        </>
      )}
    </PageContainer>
  );
}
