import { useCallback } from 'react';
import { getBranchDues } from '../api/services';
import type { BranchDueProgram, BranchDueReport } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { MSIcon } from '../components/MSIcon';
import { PageContainer } from '../components/PageContainer';
import { ReportTabs } from '../components/ReportTabs';
import { ErrorState, NoBranchEmptyState } from '../components/StateViews';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatTaka } from '../utils/money';

const programColumns: DataTableColumn<BranchDueProgram>[] = [
  {
    key: 'program',
    header: 'Program',
    render: (row) => <span className="font-title text-title-sm text-on-surface">{row.programName}</span>,
  },
  {
    key: 'students',
    header: 'Students with Due',
    align: 'right',
    render: (row) => (
      <span className="font-mono text-mono-md tabular-nums text-on-surface">{row.studentCount}</span>
    ),
  },
  {
    key: 'due',
    header: 'Total Outstanding Due',
    align: 'right',
    render: (row) => (
      <span className="font-mono text-mono-md tabular-nums text-error">{formatTaka(row.totalDueAmount)}</span>
    ),
  },
];

/**
 * Presentational report view (server values only — nothing is summed or
 * recalculated in the browser). Exported for unit testing.
 */
export function BranchDueReportView({ report }: { report: BranchDueReport }) {
  return (
    <div className="flex flex-col gap-6">
      <section className="grid grid-cols-1 gap-4 sm:grid-cols-3" aria-label="Branch dues summary">
        <div className="flex h-full flex-col justify-between gap-1 rounded-xl border-2 border-primary bg-secondary-container/35 p-6">
          <div className="flex items-center justify-between gap-2">
            <span className="font-label text-label-md text-primary">Total Outstanding Due</span>
            <MSIcon name="account_balance" className="text-[18px] text-primary" />
          </div>
          <span className="font-mono text-display-sm tabular-nums text-primary">
            {formatTaka(report.totalDueAmount)}
          </span>
          <span className="font-body text-body-sm text-on-surface-variant">
            {report.branchName} ({report.branchCode})
          </span>
        </div>
        <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
          <span className="font-label text-label-md text-on-surface-variant">Students with Due</span>
          <span className="font-mono text-display-sm tabular-nums text-on-surface">{report.studentCount}</span>
          <span className="font-body text-body-sm text-on-surface-variant">Positive outstanding balance only</span>
        </div>
        <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
          <span className="font-label text-label-md text-on-surface-variant">Programs</span>
          <span className="font-mono text-display-sm tabular-nums text-on-surface">{report.programs.length}</span>
          <span className="font-body text-body-sm text-on-surface-variant">With admitted students in this branch</span>
        </div>
      </section>

      <section aria-labelledby="branch-dues-by-program">
        <h2 id="branch-dues-by-program" className="mb-3 font-headline text-title-lg text-on-surface">
          Outstanding Dues by Program
        </h2>
        <DataTable
          columns={programColumns}
          rows={report.programs}
          rowKey={(row) => row.programId}
          caption="Outstanding dues by program"
          emptyTitle="No outstanding dues"
          emptyDescription="Every student in this branch is fully paid, or no students have been admitted yet."
        />
      </section>
    </div>
  );
}

export function BranchDues() {
  const { selectedBranch, selectedBranchId } = useBranch();

  const fetchReport = useCallback(async () => {
    if (!selectedBranchId) return null;
    return getBranchDues(selectedBranchId);
  }, [selectedBranchId]);

  const { data: report, loading, error, reload } = useAsyncData(fetchReport);

  if (!selectedBranch) {
    return (
      <PageContainer
        title="Branch Dues"
        description="Outstanding student balances for the selected branch, grouped by program."
      >
        <ReportTabs active="dues" />
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  return (
    <PageContainer
      title="Branch Dues"
      description="Outstanding student balances for the selected branch, grouped by program."
    >
      <ReportTabs active="dues" />

      {error ? (
        <div className="rounded-xl border border-outline-variant bg-surface-container-lowest">
          <ErrorState message={error} onRetry={reload} />
        </div>
      ) : report ? (
        <BranchDueReportView report={report} />
      ) : (
        <div className="space-y-4" aria-label="Loading branch dues">
          <div className="grid gap-4 sm:grid-cols-3">
            <div className="h-32 animate-pulse rounded-xl bg-surface-container" />
            <div className="h-32 animate-pulse rounded-xl bg-surface-container" />
            <div className="h-32 animate-pulse rounded-xl bg-surface-container" />
          </div>
          <div className="h-56 animate-pulse rounded-xl bg-surface-container/70" />
          <span className="sr-only">{loading ? 'Loading…' : ''}</span>
        </div>
      )}
    </PageContainer>
  );
}
