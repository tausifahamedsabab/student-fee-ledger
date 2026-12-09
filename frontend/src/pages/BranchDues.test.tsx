import { renderToString } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import type { BranchDueReport } from '../api/types';
import { BranchDueReportView } from './BranchDues';

const SAMPLE: BranchDueReport = {
  branchId: 'branch-1',
  branchName: 'Dhanmondi',
  branchCode: '101',
  totalDueAmount: 13000,
  studentCount: 2,
  programs: [
    { programId: 'p1', programName: 'Program A', studentCount: 1, totalDueAmount: 6000 },
    { programId: 'p2', programName: 'Program B', studentCount: 1, totalDueAmount: 7000 },
    { programId: 'p3', programName: 'Program C', studentCount: 0, totalDueAmount: 0 },
  ],
};

describe('BranchDueReportView', () => {
  it('shows the server branch total and per-program rows without recomputing them', () => {
    const html = renderToString(<BranchDueReportView report={SAMPLE} />);

    expect(html).toContain('Total Outstanding Due');
    expect(html).toContain('৳13,000');
    expect(html).toContain('Program A');
    expect(html).toContain('Program B');
    expect(html).toContain('৳6,000');
    expect(html).toContain('৳7,000');
    // SSR splits text/number nodes with comment markers, so check parts.
    expect(html).toContain('Dhanmondi');
    expect(html).toContain('101');
  });

  it('shows the empty state when the branch has no programs with students', () => {
    const html = renderToString(
      <BranchDueReportView
        report={{ ...SAMPLE, totalDueAmount: 0, studentCount: 0, programs: [] }}
      />,
    );

    expect(html).toContain('No outstanding dues');
    expect(html).toContain('৳0');
  });
});
