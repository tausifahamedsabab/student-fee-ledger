import { useCallback, useMemo, useState, type FormEvent } from 'react';
import { ChevronLeft, ChevronRight, Eye, Search, Users } from 'lucide-react';
import { Link, useNavigate } from 'react-router-dom';
import { getPrograms, searchStudents } from '../api/services';
import type { PagedResponse, Student } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { PageContainer } from '../components/PageContainer';
import { NoBranchEmptyState } from '../components/StateViews';
import { StatCard } from '../components/StatCard';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatDhakaDate } from '../utils/dhakaTime';
import { formatTaka } from '../utils/money';

const PAGE_SIZE_OPTIONS = [10, 20, 50] as const;

export function Students() {
  const { selectedBranch, selectedBranchId } = useBranch();
  const navigate = useNavigate();

  const [searchInput, setSearchInput] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<number>(20);

  const fetchPrograms = useCallback(async () => {
    return (await getPrograms({ pageSize: 100 })).items;
  }, []);
  const { data: programsData } = useAsyncData(fetchPrograms);
  const programById = useMemo(() => {
    const map = new Map<string, string>();
    for (const program of programsData ?? []) map.set(program.id, program.name);
    return map;
  }, [programsData]);

  const fetchStudents = useCallback(async (): Promise<PagedResponse<Student>> => {
    return searchStudents({
      branchId: selectedBranchId ?? undefined,
      search: appliedSearch || undefined,
      page,
      pageSize,
    });
  }, [selectedBranchId, appliedSearch, page, pageSize]);

  const { data, loading, error, reload } = useAsyncData(fetchStudents);
  const students = data?.items ?? [];
  const totalCount = data?.totalCount ?? 0;
  const totalPages = data?.totalPages ?? 1;

  const handleSearchSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setAppliedSearch(searchInput.trim());
    setPage(1);
  };

  const clearSearch = () => {
    setSearchInput('');
    setAppliedSearch('');
    setPage(1);
  };

  if (!selectedBranch) {
    return (
      <PageContainer title="Students" description="Student directory and fee balances.">
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  const columns: DataTableColumn<Student>[] = [
    {
      key: 'student',
      header: 'Student',
      render: (student) => (
        <span>
          <span className="block font-medium text-slate-900">{student.name}</span>
          <span className="block text-xs text-slate-500">{student.mobile}</span>
        </span>
      ),
    },
    {
      key: 'program',
      header: 'Program',
      render: (student) => programById.get(student.programId) ?? '—',
    },
    {
      key: 'payable',
      header: 'Total Payable',
      align: 'right',
      render: (student) => (
        <span className="font-semibold text-slate-900">{formatTaka(student.totalPayable)}</span>
      ),
    },
    {
      key: 'created',
      header: 'Admitted',
      render: (student) => (
        <span className="text-slate-500">{formatDhakaDate(student.createdAtUtc)}</span>
      ),
    },
    {
      key: 'action',
      header: '',
      align: 'right',
      render: (student) => (
        <Link
          to={`/students/${student.id}`}
          onClick={(event) => event.stopPropagation()}
          className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 shadow-sm hover:bg-slate-50"
        >
          <Eye className="h-3.5 w-3.5" aria-hidden="true" />
          View
        </Link>
      ),
    },
  ];

  return (
    <PageContainer
      title="Students"
      description={`Students of ${selectedBranch.name}, searched and paged by the server.`}
      actions={
        <Link
          to="/admission"
          className="inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500"
        >
          Admit student
        </Link>
      }
    >
      <div className="grid gap-4 sm:grid-cols-3">
        <StatCard
          title="Students found"
          value={loading ? '…' : String(totalCount)}
          subtitle={appliedSearch ? `Matching “${appliedSearch}”` : selectedBranch.name}
          icon={Users}
          tone="indigo"
        />
        <StatCard
          title="Showing"
          value={students.length === 0 ? '0' : `${(page - 1) * pageSize + 1}–${(page - 1) * pageSize + students.length}`}
          subtitle={`Page ${page} of ${totalPages}`}
          icon={Users}
          tone="sky"
        />
        <StatCard title="Branch" value={selectedBranch.code} subtitle={selectedBranch.name} icon={Users} tone="emerald" />
      </div>

      <form onSubmit={handleSearchSubmit} className="flex flex-col gap-3 sm:flex-row sm:items-center">
        <div className="relative flex-1">
          <Search
            className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400"
            aria-hidden="true"
          />
          <label htmlFor="student-search" className="sr-only">
            Search students by name or mobile
          </label>
          <input
            id="student-search"
            type="search"
            value={searchInput}
            onChange={(event) => setSearchInput(event.target.value)}
            placeholder="Search by name or mobile…"
            className="w-full rounded-lg border border-slate-300 bg-white py-2 pl-9 pr-3 text-sm text-slate-900 shadow-sm placeholder:text-slate-400 focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-500/30"
          />
        </div>
        <button
          type="submit"
          className="inline-flex items-center justify-center gap-2 rounded-lg bg-slate-900 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-slate-800"
        >
          <Search className="h-4 w-4" aria-hidden="true" />
          Search
        </button>
        {appliedSearch ? (
          <button
            type="button"
            onClick={clearSearch}
            className="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700 shadow-sm hover:bg-slate-50"
          >
            Clear
          </button>
        ) : null}
        <label className="flex items-center gap-2 text-sm text-slate-600">
          Per page
          <select
            value={pageSize}
            onChange={(event) => {
              setPageSize(Number(event.target.value));
              setPage(1);
            }}
            className="rounded-lg border border-slate-300 bg-white px-2 py-2 text-sm text-slate-900 shadow-sm focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-500/30"
            aria-label="Students per page"
          >
            {PAGE_SIZE_OPTIONS.map((size) => (
              <option key={size} value={size}>
                {size}
              </option>
            ))}
          </select>
        </label>
      </form>

      <DataTable
        columns={columns}
        rows={students}
        rowKey={(student) => student.id}
        caption="Students"
        loading={loading}
        error={error}
        onRetry={reload}
        onRowClick={(student) => navigate(`/students/${student.id}`)}
        emptyTitle="No students found"
        emptyDescription={
          appliedSearch
            ? `Nothing matches “${appliedSearch}” in this branch.`
            : 'Admit the first student to get started.'
        }
      />

      <nav aria-label="Students pagination" className="flex items-center justify-between text-sm text-slate-600">
        <p>
          Page <span className="font-semibold text-slate-900">{page}</span> of{' '}
          <span className="font-semibold text-slate-900">{totalPages}</span> · {totalCount} students
        </p>
        <div className="flex items-center gap-2">
          <button
            type="button"
            disabled={loading || page <= 1}
            onClick={() => setPage((current) => Math.max(1, current - 1))}
            className="inline-flex items-center gap-1 rounded-lg border border-slate-300 bg-white px-3 py-2 font-medium text-slate-700 shadow-sm hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-50"
          >
            <ChevronLeft className="h-4 w-4" aria-hidden="true" />
            Previous
          </button>
          <button
            type="button"
            disabled={loading || page >= totalPages}
            onClick={() => setPage((current) => Math.min(totalPages, current + 1))}
            className="inline-flex items-center gap-1 rounded-lg border border-slate-300 bg-white px-3 py-2 font-medium text-slate-700 shadow-sm hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-50"
          >
            Next
            <ChevronRight className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>
      </nav>
    </PageContainer>
  );
}
