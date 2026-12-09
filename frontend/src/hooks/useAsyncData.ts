import { useCallback, useEffect, useState, type Dispatch, type SetStateAction } from 'react';
import { getUserMessage } from '../api/errorMapping';

export interface AsyncDataState<T> {
  data: T | null;
  loading: boolean;
  /** User-facing error message (RFC 7807 mapped), or null. */
  error: string | null;
  /** Re-run the fetcher. */
  reload: () => void;
  setData: Dispatch<SetStateAction<T | null>>;
}

/**
 * Fetch data whenever `fetcher` changes (callers should memoise it with
 * `useCallback` keyed by branch/date/id), exposing loading/error state and
 * a retry. Errors are mapped to user-facing messages via RFC 7807 handling.
 */
export function useAsyncData<T>(fetcher: () => Promise<T>): AsyncDataState<T> {
  const [data, setData] = useState<T | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadKey, setReloadKey] = useState(0);

  const reload = useCallback(() => {
    setReloadKey((key) => key + 1);
  }, []);

  /* eslint-disable react-hooks/set-state-in-effect -- loading flags for the async fetch lifecycle are intentional */
  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);

    fetcher()
      .then((result) => {
        if (!cancelled) setData(result);
      })
      .catch((fetchError: unknown) => {
        if (!cancelled) setError(getUserMessage(fetchError));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [fetcher, reloadKey]);
  /* eslint-enable react-hooks/set-state-in-effect */

  return { data, loading, error, reload, setData };
}
