import { describe, expect, it } from 'vitest';
import {
  ApiProblemError,
  getUserMessage,
  mapServerFieldErrors,
  toApiProblemError,
  toNetworkError,
} from './errorMapping';

describe('RFC 7807 error mapping', () => {
  it('maps ProblemDetails validation errors to field errors', () => {
    const error = toApiProblemError(
      {
        title: 'Validation failed',
        status: 400,
        detail: 'One or more validation errors occurred.',
        errors: { Name: ['The Name field is required.'], CourseIds: ['At least one course.'] },
      },
      400,
    );

    expect(error).toBeInstanceOf(ApiProblemError);
    expect(error.status).toBe(400);
    expect(error.fieldError('Name')).toBe('The Name field is required.');
    expect(getUserMessage(error)).toBe('The Name field is required.');
  });

  it('camelCases server field names for forms', () => {
    const error = toApiProblemError(
      { title: 'Validation failed', status: 400, errors: { DiscountPercent: ['bad'] } },
      400,
    );
    const mapped = mapServerFieldErrors(error);
    expect(mapped.discountPercent).toBe('bad');
    expect(mapped.DiscountPercent).toBe('bad');
  });

  it('falls back to status titles for empty bodies', () => {
    const error = toApiProblemError(null, 404);
    expect(error.title).toBe('Not found');
    expect(getUserMessage(error)).toContain('Not found');
  });

  it('maps network failures to the friendly connection message', () => {
    const error = toNetworkError(new TypeError('Failed to fetch'));
    expect(error.status).toBe(0);
    expect(getUserMessage(error)).toBe('Cannot connect to the server. Please try again.');
  });

  it('keeps 422 business-rule details', () => {
    const error = toApiProblemError(
      { title: 'Business rule violated', status: 422, detail: 'This payment has already been reversed.' },
      422,
    );
    expect(error.isValidationError).toBe(true);
    expect(getUserMessage(error)).toBe('This payment has already been reversed.');
  });
});
