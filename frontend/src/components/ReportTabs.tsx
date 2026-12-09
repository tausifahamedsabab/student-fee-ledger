import { Link } from 'react-router-dom';

export type ReportTab = 'daily' | 'dues';

const TAB_BASE =
  'inline-flex items-center gap-2 border-b-2 px-4 py-2 font-label text-label-lg transition-colors duration-100';

/** Tab switcher shared by the Daily Collection and Branch Dues reports. */
export function ReportTabs({ active }: { active: ReportTab }) {
  const dailyClass =
    active === 'daily'
      ? `${TAB_BASE} border-primary text-primary`
      : `${TAB_BASE} border-transparent text-on-surface-variant hover:text-on-surface`;
  const duesClass =
    active === 'dues'
      ? `${TAB_BASE} border-primary text-primary`
      : `${TAB_BASE} border-transparent text-on-surface-variant hover:text-on-surface`;

  return (
    <div className="flex flex-wrap items-center gap-2 border-b border-outline-variant" role="tablist" aria-label="Reports">
      <Link to="/daily-collection" role="tab" aria-selected={active === 'daily'} className={dailyClass}>
        Daily Collection
      </Link>
      <Link to="/branch-dues" role="tab" aria-selected={active === 'dues'} className={duesClass}>
        Branch Dues
      </Link>
    </div>
  );
}
