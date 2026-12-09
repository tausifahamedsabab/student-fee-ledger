import { useEffect, useState } from 'react';
import { NavLink } from 'react-router-dom';
import { formatDhaka } from '../utils/dhakaTime';
import { MSIcon } from './MSIcon';

interface SidebarProps {
  mobileOpen: boolean;
  onClose: () => void;
}

interface NavItem {
  label: string;
  to: string;
  icon: string;
}

/** Reference navigation (design-reference slides, identical on every page). */
const NAV_ITEMS: NavItem[] = [
  { label: 'Setup', to: '/setup', icon: 'tune' },
  { label: 'New Admission', to: '/admission', icon: 'person_add' },
  { label: 'Students', to: '/students', icon: 'groups' },
  { label: 'Daily Collection', to: '/daily-collection', icon: 'receipt_long' },
  { label: 'Branch Dues', to: '/branch-dues', icon: 'account_balance' },
];

function navClass(isActive: boolean): string {
  return [
    'flex min-h-[44px] items-center gap-2 rounded-lg px-4 py-2 font-label text-label-lg transition-colors duration-100',
    isActive
      ? 'bg-primary text-on-primary'
      : 'text-on-surface-variant hover:bg-surface-container-low hover:text-on-surface',
  ].join(' ');
}

function useDhakaClock(): string {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 15_000);
    return () => window.clearInterval(timer);
  }, []);
  return formatDhaka(now);
}

function SidebarContent({ onNavigate }: { onNavigate?: () => void }) {
  const clock = useDhakaClock();

  return (
    <div className="flex h-full flex-col">
      <nav aria-label="Primary" className="flex flex-1 flex-col gap-1 p-4">
        {NAV_ITEMS.map((item) => (
          <NavLink
            key={item.to}
            to={item.to}
            onClick={onNavigate}
            className={({ isActive }) => navClass(isActive)}
          >
            <MSIcon name={item.icon} className="shrink-0 text-[20px]" />
            <span>{item.label}</span>
          </NavLink>
        ))}
      </nav>
      <div className="mx-4 mb-4 flex flex-col gap-1 border-t border-outline-variant/60 px-1 pt-4">
        <span className="font-label text-label-sm text-on-surface-variant">System Time (BST)</span>
        <span className="whitespace-nowrap font-mono text-[12px] leading-tight tabular-nums text-on-surface">{clock}</span>
      </div>
    </div>
  );
}

export function Sidebar({ mobileOpen, onClose }: SidebarProps) {
  return (
    <>
      {/* Desktop: 240px persistent sidebar under the top bar */}
      <aside className="sticky top-16 hidden h-[calc(100vh-4rem)] w-[240px] shrink-0 self-start border-r border-outline-variant bg-surface-container-lowest print:hidden lg:block">
        <SidebarContent />
      </aside>

      {/* Mobile drawer */}
      <div
        className={`fixed inset-0 z-50 print:hidden lg:hidden ${mobileOpen ? '' : 'pointer-events-none'}`}
        aria-hidden={!mobileOpen}
      >
        <div
          className={`absolute inset-0 bg-on-surface/40 transition-opacity duration-200 ${
            mobileOpen ? 'opacity-100' : 'opacity-0'
          }`}
          onClick={onClose}
        />
        <aside
          className={`absolute inset-y-0 left-0 w-[260px] border-r border-outline-variant bg-surface-container-lowest shadow-xl transition-transform duration-200 ${
            mobileOpen ? 'translate-x-0' : '-translate-x-full'
          }`}
        >
          <button
            type="button"
            onClick={onClose}
            aria-label="Close navigation"
            className="absolute right-3 top-3 rounded-lg p-1.5 text-on-surface-variant hover:bg-surface-container-low"
          >
            <MSIcon name="close" className="text-[20px]" />
          </button>
          <SidebarContent onNavigate={onClose} />
        </aside>
      </div>
    </>
  );
}
