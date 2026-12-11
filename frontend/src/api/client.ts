/**
 * Typed fetch client for the Student Fee Ledger API.
 *
 * The API base URL comes from the centralized environment configuration
 * (`apiBaseUrl` in `./env`, sourced from `VITE_API_BASE_URL` — see
 * `frontend/.env.example`). Every request in the app goes through this
 * client, so the env var is the single source of truth for the backend
 * origin.
 *
 * Every non-2xx response is expected to be RFC 7807 ProblemDetails and is
 * thrown as an `ApiProblemError` (see `errorMapping.ts`).
 */

import { toApiProblemError, toNetworkError } from './errorMapping';
import { apiBaseUrl } from './env';

export { apiBaseUrl };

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
