/**
 * Centralized frontend environment configuration.
 *
 * Single source of truth for the backend origin: `VITE_API_BASE_URL`
 * (see `frontend/.env.example` — copy it to `.env.local` for local
 * development). Vite bakes the value in at build time.
 *
 * When the variable is unset, API calls use the relative `/api` path
 * (same-origin deployments behind a reverse proxy). No backend URL is
 * hardcoded in application code; local development therefore requires
 * setting `VITE_API_BASE_URL` via `.env.local` (see `.env.example`).
 */

/**
 * Normalise the configured base URL: `.env.example` sets the bare API origin
 * while deployed environments may include the `/api` prefix already —
 * accept both by appending `/api` when missing.
 */
export function normalizeBaseUrl(raw: string): string {
  const trimmed = raw.replace(/\/+$/, '');
  return trimmed.endsWith('/api') ? trimmed : `${trimmed}/api`;
}

/** Resolve the effective API base URL from the raw env value. */
export function resolveApiBaseUrl(raw?: string): string {
  const trimmed = raw?.trim();
  return normalizeBaseUrl(trimmed && trimmed.length > 0 ? trimmed : '/api');
}

/** Effective API base URL (always ends with `/api`). */
export const apiBaseUrl: string = resolveApiBaseUrl(import.meta.env.VITE_API_BASE_URL);
