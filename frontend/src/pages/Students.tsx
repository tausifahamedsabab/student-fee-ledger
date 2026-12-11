import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { searchStudents } from '../api/services';
import type { PagedResponse, StudentListItem } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { MSIcon } from '../components/MSIcon';
import { PageContainer } from '../components/PageContainer';
import { NoBranchEmptyState } from '../components/StateViews';
import { PRIMARY_BUTTON_CLASSES, SECONDARY_BUTTON_CLASSES } from '../components/formClasses';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatTaka } from '../utils/money';

const PAGE_SIZE_OPTIONS = [10, 20, 50] as const;
const SEARCH_DEBOUNCE_MS = 300;

export function Students() {
  const { selectedBranch } = useBranch();
  const navigate = useNavigate();

  const [searchInput, setSearchInput] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<number>(20);

  // Debounced search: typing applies after a short pause (server-side
  // filtering + paging; never fetched-all-then-filtered locally).
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setAppliedSearch((current) => {
        const next = searchInput.trim();
        return current === next ? current : next;
      });
      setPage(1);
    }, SEARCH_DEBOUNCE_MS);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  // Intentionally NOT scoped to the currently selected branch: this page
  // lists all admitted students (the "Admitted branch" column shows each
  // student's own branch). Scoping to the selected branch hid every student
  // whenever the auto-selected branch had none, despite students existing
  // in other branches.
  const fetchStudents = useCallback(async (): Promise<PagedResponse<StudentListItem>> => {
    return searchStudents({
      search: appliedSearch || undefined,
      page,
      pageSize,
    });
  }, [appliedSearch, page, pageSize]);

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
      <PageContainer title="Students" description="All admitted students with their payable, paid and due amounts">
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  const columns: DataTableColumn<StudentListItem>[] = [
    {
      key: 'student',
      header: 'Student name',
      render: (student) => (
        <span className="flex flex-col">
          <span className="font-title text-title-sm text-on-surface">{student.name}</span>
          <span className="font-mono text-mono-sm tabular-nums text-on-surface-variant">{student.mobile}</span>
        </span>
      ),
    },
    {
      key: 'program',
      header: 'Program',
      render: (student) => <span className="font-body text-body-md text-on-surface-variant">{student.programName}</span>,
    },
    {
      key: 'branch',
      header: 'Admitted branch',
      render: (student) => (
        <span className="font-body text-body-md text-on-surface-variant">{student.branchName}</span>
      ),
    },
    {
      key: 'payable',
      header: 'Total Payable',
      align: 'right',
      render: (student) => (
        <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(student.totalPayable)}</span>
      ),
    },
    {
      key: 'paid',
      header: 'Total Paid',
      align: 'right',
      render: (student) => (
        <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(student.totalPaid)}</span>
      ),
    },
    {
      key: 'due',
      header: 'Due',
      align: 'right',
      render: (student) =>
        student.due === 0 ? (
          <span className="inline-flex items-center rounded-full bg-success-container px-2 py-1 font-label text-label-sm text-on-success-container">
            Paid
          </span>
        ) : student.due < 0 ? (
          <span className="inline-flex items-center rounded-full bg-secondary-container px-2 py-1 font-label text-label-sm text-on-secondary-container">
            Credit
          </span>
        ) : (
          <span className="font-mono text-mono-md tabular-nums text-error">{formatTaka(student.due)}</span>
        ),
    },
    {
      key: 'open',
      header: <span className="sr-only">Open</span>,
      align: 'right',
      render: (student) => (
        <Link
          to={`/students/${student.id}`}
          onClick={(event) => event.stopPropagation()}
          aria-label={`View ${student.name}`}
          className="inline-flex h-8 w-8 items-center justify-center rounded-lg text-on-surface-variant hover:bg-surface-container-low"
        >
          <MSIcon name="chevron_right" className="text-[20px]" />
        </Link>
      ),
    },
  ];

  const showingFrom = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const showingTo = (page - 1) * pageSize + students.length;

  return (
    <PageContainer
      title="Students"
      description="All admitted students with their payable, paid and due amounts"
      actions={
        <Link to="/admission" className={PRIMARY_BUTTON_CLASSES}>
          <MSIcon name="person_add" className="text-[18px]" />
          Admit student
        </Link>
      }
    >
      <form onSubmit={handleSearchSubmit} className="flex flex-wrap items-center gap-3">
        <div className="relative w-full sm:max-w-md sm:flex-1">
          <MSIcon
            name="search"
            className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-[20px] text-on-surface-variant"
          />
          <label htmlFor="student-search" className="sr-only">
            Search students by name or mobile
          </label>
          <input
            id="student-search"
            type="search"
            value={searchInput}
            onChange={(event) => setSearchInput(event.target.value)}
            placeholder="Search by name or mobile number"
            className="min-h-[40px] w-full rounded-lg border border-outline-variant bg-surface-container-lowest py-2 pl-10 pr-3 font-body text-body-md text-on-surface placeholder:text-outline focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary/20"
          />
        </div>
        <button type="submit" className={PRIMARY_BUTTON_CLASSES}>
          <MSIcon name="search" className="text-[18px]" />
          Search
        </button>
        {appliedSearch || searchInput ? (
          <button type="button" onClick={clearSearch} className={SECONDARY_BUTTON_CLASSES}>
            Clear
          </button>
        ) : null}
        <label className="ml-auto flex items-center gap-2 font-body text-body-md text-on-surface-variant">
          Per page
          <select
            value={pageSize}
            onChange={(event) => {
              setPageSize(Number(event.target.value));
              setPage(1);
            }}
            className="min-h-[40px] rounded-lg border border-outline-variant bg-surface-container-lowest px-2 py-2 font-body text-body-md text-on-surface focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary/20"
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

      <div className="flex flex-col gap-3">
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
              ? `No student found for ‘${appliedSearch}’. Check the spelling or mobile number, or clear the search filter to view all students.`
              : 'Admit the first student to get started.'
          }
          emptyAction={
            appliedSearch ? (
              <button type="button" onClick={clearSearch} className={SECONDARY_BUTTON_CLASSES}>
                Clear search
              </button>
            ) : undefined
          }
        />

        <div className="flex flex-wrap items-center justify-between gap-3 px-1">
          <span className="font-body text-body-sm tabular-nums text-on-surface-variant">
            Showing {showingFrom}–{showingTo} of {totalCount}
          </span>
          <nav aria-label="Students pagination" className="inline-flex items-center gap-1.5">
            <button
              type="button"
              disabled={loading || page <= 1}
              onClick={() => setPage((current) => Math.max(1, current - 1))}
              className="inline-flex min-h-[36px] items-center gap-1 rounded-lg border border-outline-variant bg-surface-container-low px-3 py-1.5 font-label text-label-sm text-on-surface-variant disabled:cursor-not-allowed disabled:opacity-50"
            >
              <MSIcon name="chevron_left" className="text-[18px]" />
              Previous
            </button>
            <span aria-current="page" className="inline-flex h-9 w-9 items-center justify-center rounded-lg bg-primary font-label text-label-sm text-on-primary">
              {page}
            </span>
            <button
              type="button"
              disabled={loading || page >= totalPages}
              onClick={() => setPage((current) => Math.min(totalPages, current + 1))}
              className="inline-flex min-h-[36px] items-center gap-1 rounded-lg border border-outline-variant bg-surface-container-lowest px-3 py-1.5 font-label text-label-sm text-on-surface hover:bg-surface-container-low disabled:cursor-not-allowed disabled:opacity-50"
            >
              Next
              <MSIcon name="chevron_right" className="text-[18px]" />
            </button>
          </nav>
        </div>
      </div>
    </PageContainer>
  );
}
