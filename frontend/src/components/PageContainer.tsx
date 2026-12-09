import type { ReactNode } from 'react';

interface PageContainerProps {
  title: string;
  description?: string;
  /** Right-aligned actions in the page header (buttons, links). */
  actions?: ReactNode;
  children: ReactNode;
}

/** Page heading block per the reference: Poppins headline-lg + Commissioner body-md description. */
export function PageContainer({ title, description, actions, children }: PageContainerProps) {
  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="flex flex-col gap-1">
          <h1 className="font-headline text-headline-lg text-on-surface">{title}</h1>
          {description ? (
            <p className="max-w-prose font-body text-body-md text-on-surface-variant">{description}</p>
          ) : null}
        </div>
        {actions ? <div className="flex flex-wrap items-center gap-2">{actions}</div> : null}
      </div>
      {children}
    </div>
  );
}
