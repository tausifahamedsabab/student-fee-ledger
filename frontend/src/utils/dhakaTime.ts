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

const dhakaPartsFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: DHAKA_TIME_ZONE,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
  hour12: true,
});

/**
 * e.g. "09 Dec 2026, 3:45 PM (BST)" — the design-guideline timestamp format
 * (`DD MMM YYYY, h:mm A (BST)`), always Asia/Dhaka regardless of the
 * viewer's local timezone.
 */
export function formatDhaka(value: string | Date): string {
  const parts = dhakaPartsFormatter.formatToParts(toDate(value));
  const get = (type: string): string =>
    parts.find((part) => part.type === type)?.value ?? '';
  return `${get('day')} ${get('month')} ${get('year')}, ${get('hour')}:${get('minute')} ${get('dayPeriod').toUpperCase()} (BST)`;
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

/** Today's Asia/Dhaka business date as `YYYY-MM-DD`. */
export function todayInDhaka(): string {
  return getTodayDhakaDateInputValue();
}

/**
 * Convert a UI-entered Dhaka date + time (`YYYY-MM-DD`, `HH:MM[:SS]`) into
 * an ISO timestamp with an explicit `+06:00` offset, e.g.
 * `dhakaInputToIso('2026-12-09', '15:45')` → `'2026-12-09T15:45:00+06:00'`.
 * The browser's local timezone is never consulted. Throws on invalid input.
 */
export function dhakaInputToIso(dateStr: string, timeStr: string): string {
  if (!isValidDateInputValue(dateStr)) {
    throw new Error(`Invalid Dhaka date input value: ${dateStr}`);
  }
  const match = /^([01]\d|2[0-3]):([0-5]\d)(?::([0-5]\d))?$/.exec(timeStr.trim());
  if (!match) {
    throw new Error(`Invalid time input value: ${timeStr}`);
  }
  const seconds = match[3] ?? '00';
  return `${dateStr}T${match[1]}:${match[2]}:${seconds}+06:00`;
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
