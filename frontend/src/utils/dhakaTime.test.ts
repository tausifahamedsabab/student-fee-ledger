import { describe, expect, it } from 'vitest';
import {
  addDaysToDateInputValue,
  dhakaDateInputToStartOfDayUtc,
  formatDhakaDate,
  isValidDateInputValue,
  toDhakaDateInputValue,
} from './dhakaTime';

describe('Dhaka business time (Asia/Dhaka, UTC+6)', () => {
  it('converts a Dhaka date to its UTC start instant', () => {
    expect(dhakaDateInputToStartOfDayUtc('2026-12-09').toISOString()).toBe(
      '2026-12-08T18:00:00.000Z',
    );
  });

  it('rolls the calendar date at 18:00 UTC', () => {
    expect(toDhakaDateInputValue(new Date('2026-12-08T17:59:00Z'))).toBe('2026-12-08');
    expect(toDhakaDateInputValue(new Date('2026-12-08T18:30:00Z'))).toBe('2026-12-09');
    expect(formatDhakaDate('2026-12-08T18:30:00Z')).toBe('09 Dec 2026');
  });

  it('validates real calendar dates', () => {
    expect(isValidDateInputValue('2024-02-29')).toBe(true);
    expect(isValidDateInputValue('2026-02-29')).toBe(false);
    expect(isValidDateInputValue('09-12-2026')).toBe(false);
  });

  it('adds days across month/year boundaries', () => {
    expect(addDaysToDateInputValue('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDaysToDateInputValue('2026-12-09', -1)).toBe('2026-12-08');
  });
});
