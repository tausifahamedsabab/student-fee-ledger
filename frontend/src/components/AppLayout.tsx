import { useState } from 'react';
import { Outlet } from 'react-router-dom';
import { useBranch } from '../context/BranchContext';
import { ErrorBanner } from './StateViews';
import { Header } from './Header';
import { Sidebar } from './Sidebar';

/**
 * Application shell per the design reference: full-width 64px top bar, then
 * a 240px sidebar + fluid content row below it.
 */
export function AppLayout() {
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const { branches, branchError, reloadBranches, isLoadingBranches } = useBranch();
  // Only block the page on the FIRST load. During background reloads (e.g.
  // after creating a branch) keep the current page mounted so in-page
  // feedback such as success messages is not lost.
  const initialLoading = isLoadingBranches && branches.length === 0;

  return (
    <div className="flex min-h-screen flex-col bg-surface text-on-surface">
      <Header onMenuClick={() => setMobileNavOpen(true)} />
      <div className="flex flex-1 items-start">
        <Sidebar mobileOpen={mobileNavOpen} onClose={() => setMobileNavOpen(false)} />
        <main className="min-w-0 flex-1 px-4 py-6 sm:px-6 lg:px-8 lg:py-8">
          <div className="mx-auto w-full max-w-[1400px]">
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
                <div className="h-8 w-56 animate-pulse rounded-lg bg-surface-container" />
                <div className="h-4 w-96 max-w-full animate-pulse rounded-lg bg-surface-container" />
                <div className="h-64 animate-pulse rounded-xl bg-surface-container/70" />
              </div>
            ) : (
              <Outlet />
            )}
          </div>
        </main>
      </div>
      <footer className="border-t border-outline-variant px-4 py-3 text-center font-label text-label-sm text-on-surface-variant print:hidden sm:px-6">
        Business day: Asia/Dhaka (BST) · Amounts in whole Taka (৳)
      </footer>
    </div>
  );
}
