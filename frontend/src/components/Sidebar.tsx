import { GraduationCap, ShieldCheck, Settings, UserPlus, Users, Wallet, X } from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { NavLink } from 'react-router-dom';

interface SidebarProps {
  mobileOpen: boolean;
  onClose: () => void;
}

interface NavItem {
  label: string;
  description: string;
  to: string;
  icon: LucideIcon;
}

const NAV_ITEMS: NavItem[] = [
  { label: 'Setup', description: 'Branches, classes & fees', to: '/setup', icon: Settings },
  { label: 'Admission', description: 'Admit a new student', to: '/admission', icon: UserPlus },
  { label: 'Students', description: 'Directory & balances', to: '/students', icon: Users },
  { label: 'Daily Collection', description: "Today's receipts", to: '/daily-collection', icon: Wallet },
];

function branchNavClass(isActive: boolean): string {
  return [
    'group flex items-start gap-3 rounded-xl px-3 py-2.5 text-sm transition-colors',
    isActive
      ? 'bg-indigo-600 text-white shadow-sm shadow-indigo-950/30'
      : 'text-slate-300 hover:bg-white/5 hover:text-white',
  ].join(' ');
}

function SidebarContent({ onNavigate }: { onNavigate?: () => void }) {
  return (
    <div className="flex h-full flex-col">
      {/* Brand */}
      <div className="flex items-center gap-3 px-5 pb-6 pt-6">
        <span className="flex h-11 w-11 items-center justify-center rounded-xl bg-indigo-600 text-white shadow-lg shadow-indigo-950/40">
          <GraduationCap className="h-6 w-6" aria-hidden="true" />
        </span>
        <div className="min-w-0">
          <p className="truncate text-[15px] font-bold leading-tight text-white">
            Student Fee Ledger
          </p>
          <p className="text-xs text-slate-400">School finance admin</p>
        </div>
      </div>

      {/* Navigation */}
      <nav aria-label="Primary" className="flex-1 space-y-1 px-3">
        <p className="px-3 pb-2 text-[11px] font-semibold uppercase tracking-widest text-slate-500">
          Workspace
        </p>
        {NAV_ITEMS.map((item) => {
          const Icon = item.icon;
          return (
            <NavLink
              key={item.to}
              to={item.to}
              onClick={onNavigate}
              className={({ isActive }) => branchNavClass(isActive)}
            >
              <Icon
                className="mt-0.5 h-5 w-5 shrink-0"
                aria-hidden="true"
              />
              <span className="min-w-0">
                <span className="block font-medium leading-tight">{item.label}</span>
                <span
                  className={`block truncate text-xs leading-tight ${
                    'text-current opacity-70'
                  }`}
                >
                  {item.description}
                </span>
              </span>
            </NavLink>
          );
        })}
      </nav>

      {/* Footer */}
      <div className="mx-3 mb-4 rounded-xl border border-white/10 bg-white/5 p-4">
        <div className="flex items-center gap-2 text-sm font-medium text-white">
          <ShieldCheck className="h-4 w-4 text-emerald-400" aria-hidden="true" />
          Admin Office
        </div>
        <p className="mt-1 text-xs leading-relaxed text-slate-400">
          Connected to the live API. Receipt numbers are issued gaplessly per
          branch by the server.
        </p>
      </div>
    </div>
  );
}

export function Sidebar({ mobileOpen, onClose }: SidebarProps) {
  return (
    <>
      {/* Desktop */}
      <aside className="fixed inset-y-0 left-0 z-40 hidden w-72 bg-slate-950 print:hidden lg:block">
        <SidebarContent />
      </aside>

      {/* Mobile drawer */}
      <div
        className={`fixed inset-0 z-50 print:hidden lg:hidden ${mobileOpen ? '' : 'pointer-events-none'}`}
        aria-hidden={!mobileOpen}
      >
        <div
          className={`absolute inset-0 bg-slate-950/60 transition-opacity duration-200 ${
            mobileOpen ? 'opacity-100' : 'opacity-0'
          }`}
          onClick={onClose}
        />
        <aside
          className={`absolute inset-y-0 left-0 w-72 bg-slate-950 shadow-2xl transition-transform duration-200 ${
            mobileOpen ? 'translate-x-0' : '-translate-x-full'
          }`}
        >
          <button
            type="button"
            onClick={onClose}
            aria-label="Close navigation"
            className="absolute right-3 top-4 rounded-lg p-1.5 text-slate-300 hover:bg-white/10 hover:text-white"
          >
            <X className="h-5 w-5" aria-hidden="true" />
          </button>
          <SidebarContent onNavigate={onClose} />
        </aside>
      </div>
    </>
  );
}
