import { useBranch } from '../context/BranchContext';
import { MSIcon } from './MSIcon';

interface HeaderProps {
  onMenuClick: () => void;
}

/**
 * Global top bar (64px), per the design reference: wallet logo + app name on
 * the left, "Current Branch:" selector on the right.
 */
export function Header({ onMenuClick }: HeaderProps) {
  const { branches, selectedBranchId, selectBranch, isLoadingBranches } = useBranch();

  return (
    <header className="sticky top-0 z-30 flex h-16 items-center justify-between gap-4 border-b border-outline-variant bg-surface-container-lowest px-4 sm:px-6 lg:px-6 print:hidden">
      <div className="flex min-w-0 items-center gap-4">
        <button
          type="button"
          onClick={onMenuClick}
          aria-label="Open navigation"
          className="inline-flex h-10 w-10 shrink-0 items-center justify-center rounded-lg text-on-surface-variant hover:bg-surface-container-low lg:hidden"
        >
          <MSIcon name="menu" className="text-[24px]" />
        </button>
        <div className="flex min-w-0 items-center gap-2">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-primary text-on-primary">
            <MSIcon name="account_balance_wallet" className="text-[20px]" />
          </span>
          <span className="flex min-w-0 flex-col">
            <span className="truncate font-headline text-title-md leading-tight text-on-surface">
              Student Fee &amp; Due Ledger
            </span>
            <span className="truncate font-label text-label-sm text-on-surface-variant">
              Internal Counter
            </span>
          </span>
        </div>
      </div>

      <div className="flex shrink-0 items-center gap-2">
        <span
          aria-hidden="true"
          className="hidden items-center gap-1 font-label text-label-md text-on-surface-variant sm:inline-flex"
        >
          <MSIcon name="storefront" className="text-[18px] text-primary" />
          Current Branch:
        </span>
        <label htmlFor="branch-select" className="sr-only">
          Selected branch
        </label>
        <select
          id="branch-select"
          aria-label="Selected branch"
          value={selectedBranchId ?? ''}
          disabled={isLoadingBranches || branches.length === 0}
          onChange={(event) => selectBranch(event.target.value)}
          className="min-h-[40px] w-36 cursor-pointer appearance-none rounded-lg border border-primary/40 bg-surface-container-low py-1.5 pl-4 pr-10 font-title text-title-sm text-on-surface focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary/20 disabled:cursor-not-allowed disabled:opacity-60 sm:w-56"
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
      </div>
    </header>
  );
}
