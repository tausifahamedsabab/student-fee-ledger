import { useState } from 'react';
import { Outlet } from 'react-router-dom';
import { useBranch } from '../context/BranchContext';
import { Header } from './Header';
import { Sidebar } from './Sidebar';
import { ErrorBanner } from './StateViews';

export function AppLayout() {
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const { branches, branchError, reloadBranches, isLoadingBranches } = useBranch();
  // Only block the page on the FIRST load. During background reloads (e.g.
  // after creating a branch) keep the current page mounted so in-page
  // feedback such as success messages is not lost.
  const initialLoading = isLoadingBranches && branches.length === 0;

  return (
    <div className="min-h-screen bg-slate-100 text-slate-900">
      <Sidebar mobileOpen={mobileNavOpen} onClose={() => setMobileNavOpen(false)} />
      <div className="flex min-h-screen flex-col print:pl-0 lg:pl-72">
        <Header onMenuClick={() => setMobileNavOpen(true)} />
        <main className="mx-auto w-full max-w-[1400px] flex-1 px-4 py-6 sm:px-6 lg:px-8 lg:py-8">
          {branchError ? (
            <div className="mb-6">
              <ErrorBanner
                message={`Could not load branches: ${branchError}`}
                onRetry={reloadBranches}
              />
            </div>
          ) : null}
          {initialLoading ? (
            <div className="space-y-4" aria-label="Loading">
              <div className="h-8 w-56 animate-pulse rounded bg-slate-200" />
              <div className="h-4 w-96 max-w-full animate-pulse rounded bg-slate-200" />
              <div className="h-64 animate-pulse rounded-xl bg-slate-200/70" />
            </div>
          ) : (
            <Outlet />
          )}
        </main>
        <footer className="border-t border-slate-200 px-4 py-4 text-center text-xs text-slate-400 print:hidden sm:px-6 lg:px-8">
          Student Fee Ledger · Business day: Asia/Dhaka · Amounts in whole Taka (৳)
        </footer>
      </div>
    </div>
  );
}
