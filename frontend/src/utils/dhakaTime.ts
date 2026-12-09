/**
 * Dhaka business-time utilities.
 *
 * Project rule: timestamps are stored as timestamptz in UTC; the business
 * "day" is Asia/Dhaka (UTC+06:00, no DST since 2009). These helpers format
 * instants in Asia/Dhaka and convert `<input type="date">` values
 * (YYYY-MM-DD, Dhaka business date) to/from UTC instants without ever
 * depending on the viewer's local timezone.
 */

export const DHAKA_TIME_ZONE = 'Asia/Dhaka';

/** Fixed Asia/Dhaka offset from UTC. */
const DHAKA_OFFSET_MS = 6 * 60 * 60 * 1000;

const dateFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: DHAKA_TIME_ZONE,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
});

const dateTimeFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: DHAKA_TIME_ZONE,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hour12: true,
});

function toDate(value: string | Date): Date {
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    throw new Error(`Invalid date value: ${String(value)}`);
  }
  return date;
}

/** e.g. "09 Dec 2026" — calendar date in Asia/Dhaka. */
export function formatDhakaDate(value: string | Date): string {
  return dateFormatter.format(toDate(value));
}

/** e.g. "09 Dec 2026, 03:45 pm" — instant rendered in Asia/Dhaka. */
export function formatDhakaDateTime(value: string | Date): string {
  return dateTimeFormatter.format(toDate(value));
}

/**
 * `YYYY-MM-DD` (Dhaka calendar date) for an instant — the value format used
 * by `<input type="date">` and by the daily-collection API query.
 */
export function toDhakaDateInputValue(value: Date = new Date()): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: DHAKA_TIME_ZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(value);
  const get = (type: string): string =>
    parts.find((part) => part.type === type)?.value ?? '';
  return `${get('year')}-${get('month')}-${get('day')}`;
}

export function getTodayDhakaDateInputValue(): string {
  return toDhakaDateInputValue(new Date());
}

export function isValidDateInputValue(value: string): boolean {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  if (!match) return false;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  if (month < 1 || month > 12 || day < 1 || day > 31) return false;
  const date = new Date(Date.UTC(year, month - 1, day));
  return (
    date.getUTCFullYear() === year &&
    date.getUTCMonth() === month - 1 &&
    date.getUTCDate() === day
  );
}

/**
 * UTC instant at the start (00:00) of a Dhaka business date.
 * "2026-12-09" -> "2026-12-08T18:00:00.000Z".
 */
export function dhakaDateInputToStartOfDayUtc(dateInput: string): Date {
  if (!isValidDateInputValue(dateInput)) {
    throw new Error(`Invalid date input value: ${dateInput}`);
  }
  const [year, month, day] = dateInput.split('-').map(Number) as [number, number, number];
  return new Date(Date.UTC(year, month - 1, day) - DHAKA_OFFSET_MS);
}

/** UTC instant at 23:59:59.999 of a Dhaka business date (inclusive end of day). */
export function dhakaDateInputToEndOfDayUtc(dateInput: string): Date {
  const start = dhakaDateInputToStartOfDayUtc(dateInput);
  return new Date(start.getTime() + 24 * 60 * 60 * 1000 - 1);
}

/** Add whole days to a YYYY-MM-DD Dhaka date input value. */
export function addDaysToDateInputValue(dateInput: string, days: number): string {
  const start = dhakaDateInputToStartOfDayUtc(dateInput);
  const shifted = new Date(start.getTime() + days * 24 * 60 * 60 * 1000);
  return toDhakaDateInputValue(shifted);
}
