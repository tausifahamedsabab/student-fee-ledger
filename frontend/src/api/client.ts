/**
 * Typed fetch client for the Student Fee Ledger API.
 *
 * Base URL comes from `VITE_API_BASE_URL` (see `.env.example`; required in
 * production — e.g. set on Vercel to the deployed API origin + `/api`).
 * In development builds only, it falls back to the local backend
 * (`http://localhost:8080/api`). Production builds never hardcode a
 * localhost URL: without the env var they use the relative `/api` path.
 *
 * Every non-2xx response is expected to be RFC 7807 ProblemDetails and is
 * thrown as an `ApiProblemError` (see `errorMapping.ts`).
 */

import { toApiProblemError, toNetworkError } from './errorMapping';

const envBaseUrl = import.meta.env.VITE_API_BASE_URL?.trim();
const fallbackBaseUrl = import.meta.env.DEV ? 'http://localhost:8080/api' : '/api';

/**
 * Normalise the configured base URL: `.env.example` sets the bare API origin
 * (`http://localhost:8080`) while deployed environments may include the
 * `/api` prefix already — accept both by appending `/api` when missing.
 */
function normalizeBaseUrl(raw: string): string {
  const trimmed = raw.replace(/\/+$/, '');
  return trimmed.endsWith('/api') ? trimmed : `${trimmed}/api`;
}

export const apiBaseUrl: string = normalizeBaseUrl(envBaseUrl || fallbackBaseUrl);

export interface ApiRequestOptions {
  signal?: AbortSignal;
  headers?: Record<string, string>;
}

async function parseBody(response: Response): Promise<unknown> {
  const text = await response.text();
  if (!text) return null;
  try {
    return JSON.parse(text) as unknown;
  } catch {
    return text;
  }
}

export async function apiRequest<T>(
  path: string,
  init: RequestInit & ApiRequestOptions = {},
): Promise<T> {
  const { signal, headers, ...rest } = init;
  const url = path.startsWith('http') ? path : `${apiBaseUrl}${path.startsWith('/') ? '' : '/'}${path}`;

  let response: Response;
  try {
    response = await fetch(url, {
      ...rest,
      signal,
      headers: {
        Accept: 'application/json',
        ...(rest.body ? { 'Content-Type': 'application/json' } : {}),
        ...headers,
      },
    });
  } catch (error) {
    // AbortError propagates untouched so callers can ignore stale requests.
    if (error instanceof Error && error.name === 'AbortError') throw error;
    throw toNetworkError(error);
  }

  const body = await parseBody(response);
  if (!response.ok) {
    throw toApiProblemError(body, response.status);
  }
  return body as T;
}

export const apiClient = {
  get<T>(path: string, options?: ApiRequestOptions): Promise<T> {
    return apiRequest<T>(path, { method: 'GET', ...options });
  },
  post<T>(path: string, payload: unknown, options?: ApiRequestOptions): Promise<T> {
    return apiRequest<T>(path, {
      method: 'POST',
      body: JSON.stringify(payload),
      ...options,
    });
  },
  patch<T>(path: string, payload: unknown, options?: ApiRequestOptions): Promise<T> {
    return apiRequest<T>(path, {
      method: 'PATCH',
      body: JSON.stringify(payload),
      ...options,
    });
  },
  put<T>(path: string, payload: unknown, options?: ApiRequestOptions): Promise<T> {
    return apiRequest<T>(path, {
      method: 'PUT',
      body: JSON.stringify(payload),
      ...options,
    });
  },
  delete<T>(path: string, options?: ApiRequestOptions): Promise<T> {
    return apiRequest<T>(path, { method: 'DELETE', ...options });
  },
};

/** Build a query string, skipping empty/null/undefined values. */
export function withQuery(
  path: string,
  params: Record<string, string | number | boolean | undefined | null>,
): string {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      query.set(key, String(value));
    }
  }
  const qs = query.toString();
  return qs ? `${path}?${qs}` : path;
}
