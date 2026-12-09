import { useCallback, useState } from 'react';
import { Banknote, Printer, ReceiptText, RotateCcw, Wallet } from 'lucide-react';
import { getDailyCollection } from '../api/services';
import type { Payment } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { PageContainer } from '../components/PageContainer';
import { InfoBanner, NoBranchEmptyState } from '../components/StateViews';
import { StatCard } from '../components/StatCard';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import {
  formatDhakaDateTime,
  getTodayDhakaDateInputValue,
  isValidDateInputValue,
} from '../utils/dhakaTime';
import { formatTaka } from '../utils/money';

function shortId(id: string): string {
  return id.length > 8 ? `${id.slice(0, 8)}…` : id;
}

export function DailyCollection() {
  const { selectedBranch, selectedBranchId } = useBranch();
  const [dateInput, setDateInput] = useState<string>(() => getTodayDhakaDateInputValue());
  const dateError = isValidDateInputValue(dateInput) ? undefined : 'Choose a valid date.';

  const fetchReport = useCallback(async () => {
    if (!selectedBranchId || !isValidDateInputValue(dateInput)) return null;
    return getDailyCollection(selectedBranchId, dateInput);
  }, [selectedBranchId, dateInput]);

  const { data: report, loading, error, reload } = useAsyncData(fetchReport);

  if (!selectedBranch) {
    return (
      <PageContainer title="Daily Collection" description="Daily receipts by Dhaka business day.">
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  const columns: DataTableColumn<Payment>[] = [
    {
      key: 'receipt',
      header: 'Receipt No.',
      render: (payment) => (
        <span className="font-mono text-[13px] font-medium text-slate-900">{payment.receiptNo}</span>
      ),
    },
    {
      key: 'student',
      header: 'Student',
      render: (payment) => (
        <span className="font-mono text-xs text-slate-500" title={payment.studentId}>
          {shortId(payment.studentId)}
        </span>
      ),
    },
    {
      key: 'time',
      header: 'Received (Dhaka)',
      render: (payment) => (
        <span className="text-slate-500">{formatDhakaDateTime(payment.receivedAtUtc)}</span>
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
      key: 'amount',
      header: 'Amount',
      align: 'right',
      render: (payment) => (
        <span className="font-semibold text-slate-900">{formatTaka(payment.amount)}</span>
      ),
    },
  ];

  return (
    <PageContainer
      title="Daily Collection"
      description={`Receipts issued by ${selectedBranch.name} on the selected Dhaka business day (server-computed totals).`}
      actions={
        <>
          <div>
            <label htmlFor="collection-date" className="sr-only">
              Collection date
            </label>
            <input
              id="collection-date"
              type="date"
              value={dateInput}
              max={getTodayDhakaDateInputValue()}
              onChange={(event) => setDateInput(event.target.value)}
              className={`rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 shadow-sm focus:outline-none focus:ring-2 ${
                dateError
                  ? 'border-rose-400 focus:border-rose-500 focus:ring-rose-500/25'
                  : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-500/30'
              }`}
            />
            {dateError ? (
              <p role="alert" className="mt-1 text-xs text-rose-600">
                {dateError}
              </p>
            ) : null}
          </div>
          <button
            type="button"
            onClick={() => window.print()}
            className="inline-flex items-center gap-2 rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700 shadow-sm hover:bg-slate-50"
          >
            <Printer className="h-4 w-4" aria-hidden="true" />
            Print report
          </button>
        </>
      }
    >
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          title="Collected"
          value={loading ? '…' : formatTaka(report?.totalCollectedAmount ?? 0)}
          subtitle={`${selectedBranch.code} · ${dateInput} (Dhaka)`}
          icon={Banknote}
          tone="emerald"
        />
        <StatCard
          title="Receipts issued"
          value={loading ? '…' : String(report?.postedCount ?? 0)}
          subtitle="Posted payments (server count)"
          icon={ReceiptText}
          tone="indigo"
        />
        <StatCard
          title="Reversed payments"
          value={String(report?.reversedCount ?? 0)}
          subtitle="Excluded from the collected total"
          icon={RotateCcw}
          tone="rose"
        />
        <StatCard
          title="Reversed amount"
          value={formatTaka(report?.reversedAmount ?? 0)}
          subtitle="Full reversals only"
          icon={Wallet}
          tone="amber"
        />
      </div>

      <InfoBanner>
        Receipt numbers are gapless per branch and assigned transactionally with
        each payment. A payment cannot exceed the student’s outstanding due
        (total payable minus non-reversed payments), validated by the server
        under lock.
      </InfoBanner>

      <DataTable
        columns={columns}
        rows={report?.payments ?? []}
        rowKey={(payment) => payment.id}
        caption={`Payments collected on ${dateInput}`}
        loading={loading}
        error={error}
        onRetry={reload}
        emptyTitle="No collections on this day"
        emptyDescription="Try another date, or switch branch from the header."
      />
    </PageContainer>
  );
}
