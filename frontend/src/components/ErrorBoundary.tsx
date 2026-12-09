import { Component, type ReactNode } from 'react';
import { MSIcon } from './MSIcon';

interface ErrorBoundaryProps {
  children: ReactNode;
}

interface ErrorBoundaryState {
  error: Error | null;
}

/**
 * Last-resort guard: a render crash shows a recoverable error panel instead
 * of a blank page (see design-reference error states: cloud_off + Retry).
 */
export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { error: null };

  static getDerivedStateFromError(error: Error): ErrorBoundaryState {
    return { error };
  }

  componentDidCatch(error: Error): void {
    console.error('Unhandled render error:', error);
  }

  private handleRetry = () => {
    this.setState({ error: null });
    window.location.reload();
  };

  render(): ReactNode {
    if (!this.state.error) return this.props.children;

    return (
      <div className="flex min-h-screen items-center justify-center bg-surface p-6">
        <div
          role="alert"
          className="w-full max-w-lg rounded-xl border border-error bg-surface-container-lowest p-6"
        >
          <div className="flex items-start gap-4">
            <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full bg-error-container text-error">
              <MSIcon name="cloud_off" className="text-[22px]" />
            </span>
            <div className="min-w-0">
              <h1 className="font-headline text-title-lg text-on-surface">Something went wrong</h1>
              <p className="mt-1 text-sm text-on-surface-variant">
                The page failed to load. Reloading usually fixes this; if it keeps
                happening, check the API connection and try again.
              </p>
              <button
                type="button"
                onClick={this.handleRetry}
                className="mt-4 inline-flex min-h-[40px] items-center gap-2 rounded-lg bg-primary px-4 py-2 font-label text-label-lg text-on-primary transition-colors hover:bg-primary-container"
              >
                <MSIcon name="refresh" className="text-[18px]" />
                Reload page
              </button>
            </div>
          </div>
        </div>
      </div>
    );
  }
}
