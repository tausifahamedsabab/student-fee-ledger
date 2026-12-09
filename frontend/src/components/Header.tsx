import { Building, CalendarDays, ChevronDown, Menu } from 'lucide-react';
import { useBranch } from '../context/BranchContext';
import { formatDhakaDate } from '../utils/dhakaTime';

interface HeaderProps {
  onMenuClick: () => void;
}

export function Header({ onMenuClick }: HeaderProps) {
  const { branches, selectedBranchId, selectBranch, isLoadingBranches } = useBranch();
  const todayLabel = formatDhakaDate(new Date());

  return (
    <header className="sticky top-0 z-30 border-b border-slate-200 bg-white/85 backdrop-blur print:hidden">
      <div className="mx-auto flex h-16 w-full max-w-[1400px] items-center gap-3 px-4 sm:px-6 lg:px-8">
        <button
          type="button"
          onClick={onMenuClick}
          aria-label="Open navigation"
          className="rounded-lg p-2 text-slate-600 hover:bg-slate-100 lg:hidden"
        >
          <Menu className="h-5 w-5" aria-hidden="true" />
        </button>

        <div className="hidden items-center gap-2 text-sm text-slate-500 md:flex">
          <CalendarDays className="h-4 w-4 text-slate-400" aria-hidden="true" />
          <span>
            <span className="font-medium text-slate-700">{todayLabel}</span>
            <span className="text-slate-400"> · Asia/Dhaka</span>
          </span>
        </div>

        <div className="ml-auto flex items-center gap-3 sm:gap-4">
          <span
            className="hidden rounded-full border border-emerald-200 bg-emerald-50 px-2.5 py-1 text-xs font-medium text-emerald-700 sm:inline-flex"
            title="Connected to the live API (VITE_API_BASE_URL)"
          >
            Live API
          </span>

          {/* Branch selector */}
          <div className="relative">
            <Building
              className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400"
              aria-hidden="true"
            />
            <label htmlFor="branch-select" className="sr-only">
              Selected branch
            </label>
            <select
              id="branch-select"
              value={selectedBranchId ?? ''}
              disabled={isLoadingBranches || branches.length === 0}
              onChange={(event) => selectBranch(event.target.value)}
              className="w-44 appearance-none rounded-lg border border-slate-300 bg-white py-2 pl-9 pr-9 text-sm font-medium text-slate-800 shadow-sm focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-500/30 disabled:cursor-not-allowed disabled:bg-slate-100 sm:w-52"
            >
              {isLoadingBranches && branches.length === 0 ? (
                <option value="">Loading branches…</option>
              ) : (
                branches.map((branch) => (
                  <option key={branch.id} value={branch.id}>
                    {branch.name}
                  </option>
                ))
              )}
            </select>
            <ChevronDown
              className="pointer-events-none absolute right-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400"
              aria-hidden="true"
            />
          </div>

          {/* User */}
          <div className="flex items-center gap-2.5">
            <span
              className="flex h-9 w-9 items-center justify-center rounded-full bg-indigo-600 text-xs font-bold text-white"
              aria-hidden="true"
            >
              AO
            </span>
            <span className="hidden leading-tight xl:block">
              <span className="block text-sm font-medium text-slate-800">Admin Office</span>
              <span className="block text-xs text-slate-500">Fee administrator</span>
            </span>
          </div>
        </div>
      </div>
    </header>
  );
}
