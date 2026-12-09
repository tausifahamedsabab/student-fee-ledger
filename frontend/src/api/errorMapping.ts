/**
 * RFC 7807 ProblemDetails mapping.
 *
 * The backend returns ProblemDetails with correct status codes
 * (400 validation, 404 not found, 409 conflict, 422 business rule).
 * This module normalises any such payload — or a network failure — into a
 * single `ApiProblemError` the UI can render consistently.
 */

import type { ProblemDetails } from './types';

export class ApiProblemError extends Error {
  readonly status: number;
  readonly title: string;
  readonly detail: string;
  /** Field-level validation errors from a 400 ProblemDetails payload. */
  readonly fieldErrors: Record<string, string[]>;
  readonly problem: ProblemDetails | null;
  readonly traceId?: string;

  constructor(init: {
    status: number;
    title: string;
    detail: string;
    fieldErrors?: Record<string, string[]>;
    problem?: ProblemDetails | null;
  }) {
    super(init.detail || init.title);
    this.name = 'ApiProblemError';
    this.status = init.status;
    this.title = init.title;
    this.detail = init.detail;
    this.fieldErrors = init.fieldErrors ?? {};
    this.problem = init.problem ?? null;
    this.traceId = init.problem?.traceId;
  }

  /** First validation message for a field, if the server sent one. */
  fieldError(field: string): string | undefined {
    return this.fieldErrors[field]?.[0];
  }

  get isValidationError(): boolean {
    return this.status === 400 || this.status === 422;
  }
}

/** Typed API error thrown by the client for every non-2xx/network failure. */
export type ApiError = ApiProblemError;

export function isApiError(error: unknown): error is ApiProblemError {
  return error instanceof ApiProblemError;
}

const FALLBACK_TITLES: Record<number, string> = {
  0: 'Network error',
  400: 'Validation failed',
  401: 'Session expired',
  403: 'Access denied',
  404: 'Not found',
  409: 'Conflict',
  422: 'Business rule violated',
  500: 'Server error',
};

export function titleForStatus(status: number): string {
  return FALLBACK_TITLES[status] ?? 'Unexpected error';
}

/** Short, user-facing message for a status code / ApiProblemError. */
export function getUserMessage(error: unknown): string {
  if (error instanceof ApiProblemError) {
    if (error.status === 0) {
      return 'Cannot connect to the server. Please try again.';
    }
    if (error.isValidationError) {
      const first = Object.values(error.fieldErrors)[0]?.[0];
      return first ?? error.detail ?? 'Some fields need attention.';
    }
    if (error.status === 404) return error.detail || 'The requested record was not found.';
    if (error.status === 409) {
      return error.detail || 'This conflicts with existing data. Refresh and try again.';
    }
    return error.detail || error.title;
  }
  if (error instanceof Error) return error.message;
  return 'Something went wrong. Please try again.';
}

/**
 * Build an ApiProblemError from a parsed response body + HTTP status.
 * Tolerates non-ProblemDetails bodies (plain text, empty, HTML error pages).
 */
export function toApiProblemError(body: unknown, status: number): ApiProblemError {
  const problem =
    body !== null && typeof body === 'object' ? (body as ProblemDetails) : null;

  const title = problem?.title ?? titleForStatus(status);
  const detail = problem?.detail ?? title;
  const fieldErrors = normaliseFieldErrors(problem?.errors);

  return new ApiProblemError({
    status: problem?.status ?? status,
    title,
    detail,
    fieldErrors,
    problem,
  });
}

/** Wrap a fetch/network failure (offline, DNS, CORS, abort handled by caller). */
export function toNetworkError(cause?: unknown): ApiProblemError {
  void cause; // kept for call-site compatibility; message is standardised
  return new ApiProblemError({
    status: 0,
    title: titleForStatus(0),
    detail: 'Cannot connect to the server. Please try again.',
    problem: null,
  });
}

/**
 * Map server (`ProblemDetails.errors`) field names to the frontend's
 * camelCase form fields: ASP.NET model-state keys are PascalCase
 * ("Name", "CourseIds") while our forms use camelCase ("name", "courseIds").
 * Returns the first message per field, ready for form-error state.
 */
export function mapServerFieldErrors(error: ApiProblemError): Record<string, string> {
  const mapped: Record<string, string> = {};
  for (const [field, messages] of Object.entries(error.fieldErrors)) {
    const message = messages[0];
    if (!message) continue;
    const camelField = `${field.charAt(0).toLowerCase()}${field.slice(1)}`;
    mapped[camelField] = message;
    // Keep the original key too, so forms keyed by either casing work.
    mapped[field] = message;
  }
  return mapped;
}

export function isApiProblemError(error: unknown): error is ApiProblemError {
  return error instanceof ApiProblemError;
}

function normaliseFieldErrors(
  errors: ProblemDetails['errors'],
): Record<string, string[]> {
  if (!errors || typeof errors !== 'object') return {};
  const result: Record<string, string[]> = {};
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages)) {
      result[field] = messages.map(String);
    } else if (typeof messages === 'string') {
      result[field] = [messages];
    }
  }
  return result;
}
