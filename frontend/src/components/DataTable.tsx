import type { ReactNode } from 'react';
import { EmptyState, ErrorState } from './StateViews';

export interface DataTableColumn<T> {
  key: string;
  header: ReactNode;
  /** Cell renderer. Always provide render for clarity/typing. */
  render: (row: T) => ReactNode;
  align?: 'left' | 'right' | 'center';
  className?: string;
  headerClassName?: string;
}

interface DataTableProps<T> {
  columns: DataTableColumn<T>[];
  rows: readonly T[];
  rowKey: (row: T) => string;
  caption?: string;
  loading?: boolean;
  /** User-facing error message; renders an error state instead of rows. */
  error?: string | null;
  onRetry?: () => void;
  emptyTitle?: string;
  emptyDescription?: string;
  emptyAction?: ReactNode;
  onRowClick?: (row: T) => void;
  skeletonRows?: number;
}

const ALIGN_CLASSES: Record<'left' | 'right' | 'center', string> = {
  left: 'text-left',
  right: 'text-right',
  center: 'text-center',
};

/**
 * Reference table (table-standard): white container, hairline border,
 * surface-container-low header row, Title Case headers, hover highlight.
 * Currency cells should render with `font-mono tabular-nums` (mono-md).
 */
export function DataTable<T>({
  columns,
  rows,
  rowKey,
  caption,
  loading = false,
  error = null,
  onRetry,
  emptyTitle = 'No records found',
  emptyDescription,
  emptyAction,
  onRowClick,
  skeletonRows = 5,
}: DataTableProps<T>) {
  return (
    <div className="w-full overflow-x-auto rounded-xl border border-outline-variant bg-surface-container-lowest">
      <table className="w-full border-collapse text-left" aria-busy={loading}>
        {caption ? <caption className="sr-only">{caption}</caption> : null}
        <thead className="border-b border-outline-variant bg-surface-container-low">
          <tr>
            {columns.map((column) => (
              <th
                key={column.key}
                scope="col"
                className={`whitespace-nowrap px-4 py-2 font-label text-label-sm text-on-surface-variant ${ALIGN_CLASSES[column.align ?? 'left']} ${column.headerClassName ?? ''}`}
              >
                {column.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-outline-variant/60">
          {loading ? (
            <tr>
              <td colSpan={columns.length} className="px-4 py-6">
                <div className="space-y-3" aria-label="Loading">
                  {Array.from({ length: skeletonRows }, (_, index) => (
                    <div
                      key={index}
                      className="h-4 animate-pulse rounded bg-surface-container"
                      style={{ width: `${92 - index * 7}%` }}
                    />
                  ))}
                </div>
              </td>
            </tr>
          ) : error ? (
            <tr>
              <td colSpan={columns.length}>
                <ErrorState message={error} onRetry={onRetry} />
              </td>
            </tr>
          ) : rows.length === 0 ? (
            <tr>
              <td colSpan={columns.length}>
                <EmptyState
                  title={emptyTitle}
                  description={emptyDescription}
                  action={emptyAction}
                />
              </td>
            </tr>
          ) : (
            rows.map((row) => (
              <tr
                key={rowKey(row)}
                onClick={onRowClick ? () => onRowClick(row) : undefined}
                className={`text-on-surface-variant transition-colors duration-100 ${
                  onRowClick ? 'cursor-pointer hover:bg-surface-container-low/60' : 'hover:bg-surface-container-low/40'
                }`}
              >
                {columns.map((column) => (
                  <td
                    key={column.key}
                    className={`whitespace-nowrap px-4 py-2 ${ALIGN_CLASSES[column.align ?? 'left']} ${column.className ?? ''}`}
                  >
                    {column.render(row)}
                  </td>
                ))}
              </tr>
            ))
          )}
        </tbody>
      </table>
    </div>
  );
}
