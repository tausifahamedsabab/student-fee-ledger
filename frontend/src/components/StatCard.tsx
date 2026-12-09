import type { LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';

export type StatCardTone = 'indigo' | 'emerald' | 'amber' | 'rose' | 'sky';

interface StatCardProps {
  title: string;
  value: ReactNode;
  subtitle?: string;
  icon: LucideIcon;
  tone?: StatCardTone;
}

const TONE_CLASSES: Record<StatCardTone, string> = {
  indigo: 'text-primary',
  emerald: 'text-success',
  amber: 'text-warning',
  rose: 'text-error',
  sky: 'text-secondary',
};

/**
 * Reference-style summary card: small label + large Source Code Pro figure.
 * Pages being rewritten to the reference layouts inline this pattern; this
 * shared component remains for any call site not yet migrated.
 */
export function StatCard({ title, value, subtitle, icon: Icon, tone = 'indigo' }: StatCardProps) {
  return (
    <div className="flex h-full flex-col justify-between gap-1 rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
      <div className="flex items-center justify-between gap-2">
        <span className="font-label text-label-md text-on-surface-variant">{title}</span>
        <Icon className="h-5 w-5 text-primary" aria-hidden="true" />
      </div>
      <span className={`font-mono text-display-sm tabular-nums ${TONE_CLASSES[tone]}`}>{value}</span>
      {subtitle ? <span className="font-body text-body-sm text-on-surface-variant">{subtitle}</span> : null}
    </div>
  );
}
