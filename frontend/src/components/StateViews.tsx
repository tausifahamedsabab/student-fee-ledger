import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { MSIcon } from './MSIcon';
import { SECONDARY_BUTTON_CLASSES } from './formClasses';

interface EmptyStateProps {
  title: string;
  description?: string;
  action?: ReactNode;
}

/** Reference empty state: muted icon disc, title, helper text. */
export function EmptyState({ title, description, action }: EmptyStateProps) {
  return (
    <div className="flex flex-col items-center gap-2 px-6 py-12 text-center">
      <span className="flex h-12 w-12 items-center justify-center rounded-full bg-surface-container-low text-on-surface-variant">
        <MSIcon name="inbox" className="text-[24px]" />
      </span>
      <h3 className="mt-2 font-headline text-title-md text-on-surface">{title}</h3>
      {description ? (
        <p className="max-w-prose font-body text-body-sm text-on-surface-variant">{description}</p>
      ) : null}
      {action ? <div className="mt-3">{action}</div> : null}
    </div>
  );
}

/**
 * First-run empty state shown on branch-scoped pages when no branches
 * exist yet (fresh database): explains the situation and links to Setup,
 * where the first branch is created. Never render a blank page instead.
 */
export function NoBranchEmptyState() {
  return (
    <div className="rounded-xl border border-outline-variant bg-surface-container-lowest">
      <div className="flex flex-col items-center gap-2 px-6 py-12 text-center">
        <span className="flex h-12 w-12 items-center justify-center rounded-full bg-secondary-container text-on-secondary-container">
          <MSIcon name="storefront" className="text-[24px]" />
        </span>
        <h3 className="mt-2 font-headline text-title-md text-on-surface">No branches yet</h3>
        <p className="max-w-prose font-body text-body-sm text-on-surface-variant">
          This workspace has no branches. Create your first branch in Setup to
          start admitting students and collecting fees.
        </p>
        <Link to="/setup" className={`${SECONDARY_BUTTON_CLASSES} mt-3`}>
          Create a branch in Setup
          <MSIcon name="arrow_forward" className="text-[18px]" />
        </Link>
      </div>
    </div>
  );
}

interface ErrorStateProps {
  message: string;
  onRetry?: () => void;
}

/** Reference error state panel (cloud_off icon + Retry). */
export function ErrorState({ message, onRetry }: ErrorStateProps) {
  return (
    <div role="alert" className="flex flex-col items-center gap-2 px-6 py-12 text-center">
      <span className="flex h-12 w-12 items-center justify-center rounded-full bg-error-container text-error">
        <MSIcon name="cloud_off" className="text-[24px]" />
      </span>
      <h3 className="mt-2 font-headline text-title-md text-on-surface">Connection error</h3>
      <p className="max-w-prose font-body text-body-md text-on-surface-variant">{message}</p>
      {onRetry ? (
        <button type="button" onClick={onRetry} className={`${SECONDARY_BUTTON_CLASSES} mt-3`}>
          <MSIcon name="refresh" className="text-[18px]" />
          Try again
        </button>
      ) : null}
    </div>
  );
}

interface ErrorBannerProps {
  message: string;
  onRetry?: () => void;
}

/** Inline page-level error banner (e.g. branch loading failed). */
export function ErrorBanner({ message, onRetry }: ErrorBannerProps) {
  return (
    <div
      role="alert"
      className="flex items-start gap-3 rounded-xl border border-error bg-error-container/40 px-4 py-3"
    >
      <MSIcon name="error" className="mt-0.5 shrink-0 text-[20px] text-error" />
      <p className="flex-1 font-body text-body-md text-on-error-container">{message}</p>
      {onRetry ? (
        <button
          type="button"
          onClick={onRetry}
          className="inline-flex shrink-0 items-center gap-1.5 rounded-lg border border-error/50 bg-surface-container-lowest px-3 py-1 font-label text-label-sm text-on-error-container hover:bg-error-container"
        >
          <MSIcon name="refresh" className="text-[16px]" />
          Retry
        </button>
      ) : null}
    </div>
  );
}

interface InfoBannerProps {
  children: ReactNode;
}

/** Neutral notice (e.g. domain notes); surface-container-low callout per the reference. */
export function InfoBanner({ children }: InfoBannerProps) {
  return (
    <div className="flex items-start gap-2 rounded-xl border border-outline-variant/60 bg-surface-container-low px-4 py-3">
      <MSIcon name="info" className="mt-0.5 shrink-0 text-[18px] text-primary" />
      <div className="font-body text-body-sm text-on-surface-variant">{children}</div>
    </div>
  );
}
