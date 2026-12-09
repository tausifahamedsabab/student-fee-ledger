import { describe, expect, it } from 'vitest';
import {
  addDaysToDateInputValue,
  dhakaDateInputToStartOfDayUtc,
  dhakaInputToIso,
  formatDhaka,
  formatDhakaDate,
  isValidDateInputValue,
  toDhakaDateInputValue,
  todayInDhaka,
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

  it('formats guideline timestamps in Asia/Dhaka with (BST)', () => {
    // 09:45 UTC = 15:45 in Dhaka.
    expect(formatDhaka('2026-12-09T09:45:00Z')).toBe('09 Dec 2026, 3:45 PM (BST)');
  });

  it('todayInDhaka returns a valid YYYY-MM-DD Dhaka date', () => {
    const today = todayInDhaka();
    expect(today).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(isValidDateInputValue(today)).toBe(true);
  });

  it('converts Dhaka date+time inputs to ISO with explicit +06:00 offset', () => {
    expect(dhakaInputToIso('2026-12-09', '15:45')).toBe('2026-12-09T15:45:00+06:00');
    expect(dhakaInputToIso('2026-12-09', '03:05:30')).toBe('2026-12-09T03:05:30+06:00');
    expect(() => dhakaInputToIso('2026-02-29', '10:00')).toThrow();
    expect(() => dhakaInputToIso('2026-12-09', '24:00')).toThrow();
    expect(() => dhakaInputToIso('2026-12-09', '9:45')).toThrow();
  });

  it('adds days across month/year boundaries', () => {
    expect(addDaysToDateInputValue('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDaysToDateInputValue('2026-12-09', -1)).toBe('2026-12-08');
  });
});
