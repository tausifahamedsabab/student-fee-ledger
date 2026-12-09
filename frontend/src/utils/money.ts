/**
 * Money utilities — integer Taka only.
 *
 * Project rule: all money is whole Taka (backend `bigint`). Floating-point
 * arithmetic is never used for money. Values are held as JS `number`s but
 * every value is validated to be a safe integer, and parsing/discount math
 * goes through `BigInt` so no fractional Taka can appear.
 */

/** Whole Taka amount. Always an integer; use the helpers below to create/check values. */
export type Taka = number;

export const TAKA_SYMBOL = '৳';

export function isTaka(value: number): boolean {
  return Number.isSafeInteger(value);
}

export function assertTaka(value: number, label = 'amount'): Taka {
  if (!Number.isSafeInteger(value)) {
    throw new Error(`${label} must be a whole-Taka integer, got: ${value}`);
  }
  return value;
}

function assertSafeIntegerResult(value: bigint, label: string): Taka {
  const max = BigInt(Number.MAX_SAFE_INTEGER);
  if (value > max || value < -max) {
    throw new Error(`${label} exceeds the safe integer range`);
  }
  return Number(value);
}

/**
 * Parse a user-typed Taka amount (digits, optional commas, optional leading
 * negative sign). Returns `null` for anything that is not a whole number.
 * Uses BigInt internally so values like "1.5" or "99999999999999999999"
 * are rejected rather than silently rounded.
 */
export function parseTakaInput(raw: string): Taka | null {
  const cleaned = raw.trim().replace(/,/g, '');
  if (!/^-?\d+$/.test(cleaned)) return null;
  try {
    return assertSafeIntegerResult(BigInt(cleaned), 'amount');
  } catch {
    return null;
  }
}

const takaFormatter = new Intl.NumberFormat('en-IN', {
  maximumFractionDigits: 0,
});

/** Grouped digits only, e.g. 1250000 -> "12,50,000" (lakh grouping used in BD/IN). */
export function formatTakaDigits(amount: Taka): string {
  assertTaka(amount);
  return takaFormatter.format(Math.abs(amount));
}

/** e.g. 1250000 -> "৳12,50,000"; negative -> "-৳1,200". */
export function formatTaka(amount: Taka): string {
  assertTaka(amount);
  const sign = amount < 0 ? '-' : '';
  return `${sign}${TAKA_SYMBOL}${formatTakaDigits(amount)}`;
}

export function addTaka(a: Taka, b: Taka): Taka {
  assertTaka(a, 'first amount');
  assertTaka(b, 'second amount');
  return assertSafeIntegerResult(BigInt(a) + BigInt(b), 'sum');
}

export function subtractTaka(a: Taka, b: Taka): Taka {
  assertTaka(a, 'first amount');
  assertTaka(b, 'second amount');
  return assertSafeIntegerResult(BigInt(a) - BigInt(b), 'difference');
}

export function sumTaka(amounts: readonly Taka[]): Taka {
  let total = 0n;
  for (const amount of amounts) {
    assertTaka(amount);
    total += BigInt(amount);
  }
  return assertSafeIntegerResult(total, 'total');
}

/**
 * Discount in basis points (100 bp = 1%), rounded half away from zero —
 * mirrors the backend rule `Math.Round(..., MidpointRounding.AwayFromZero)`.
 * All math is BigInt integer math; no floats are involved.
 *
 * Example: discountTaka(999, 1250) -> 125  (12.50% of ৳999 = 124.875 -> 125)
 */
export function discountTaka(amount: Taka, basisPoints: number): Taka {
  assertTaka(amount);
  if (!Number.isSafeInteger(basisPoints) || basisPoints < 0 || basisPoints > 10_000) {
    throw new Error(`basisPoints must be an integer in [0, 10000], got: ${basisPoints}`);
  }
  const numerator = BigInt(amount) * BigInt(basisPoints); // divide by 10000 below
  const denominator = 10_000n;
  const quotient = numerator / denominator;
  const remainder = numerator % denominator;
  const absRemainder = remainder < 0n ? -remainder : remainder;
  const roundAway = absRemainder * 2n >= denominator;
  const adjusted = roundAway
    ? quotient + (numerator < 0n ? -1n : 1n)
    : quotient;
  return assertSafeIntegerResult(adjusted, 'discount');
}

export function discountedTaka(amount: Taka, basisPoints: number): Taka {
  return subtractTaka(amount, discountTaka(amount, basisPoints));
}

/**
 * Parse a percent string such as "12.5" or "12.50%" into integer basis
 * points (1250). Returns `null` if unparseable or outside [0, 100].
 * String/BigInt based — never converts through a float.
 */
export function parsePercentToBasisPoints(raw: string): number | null {
  const cleaned = raw.trim().replace(/%$/, '').trim();
  if (!/^\d{1,3}(\.\d{1,2})?$/.test(cleaned)) return null;
  const [wholePart = '0', fractionPart = ''] = cleaned.split('.');
  const whole = BigInt(wholePart);
  const fraction = BigInt((fractionPart + '00').slice(0, 2));
  const basisPoints = whole * 100n + fraction;
  if (basisPoints > 10_000n) return null;
  return Number(basisPoints);
}

/**
 * Convert integer basis points to the JSON number the API expects for a
 * decimal percentage (1250 -> 12.5). This is a percentage, not money, so a
 * plain number is correct here; all money math stays integer-based.
 */
export function basisPointsToPercentNumber(basisPoints: number): number {
  return basisPoints / 100;
}

/** Display a backend decimal percentage, trimming trailing zeros, e.g. 12.5 -> "12.5%", 10 -> "10%". */
export function formatDiscountPercent(percent: number): string {
  return `${String(percent)}%`;
}

/** Format basis points as a percent label, e.g. 1250 -> "12.5%". */
export function formatBasisPoints(basisPoints: number): string {
  if (!Number.isSafeInteger(basisPoints) || basisPoints < 0) {
    throw new Error(`basisPoints must be a non-negative integer, got: ${basisPoints}`);
  }
  const whole = Math.trunc(basisPoints / 100);
  const fraction = basisPoints % 100;
  if (fraction === 0) return `${whole}%`;
  const fractionText = String(fraction).padStart(2, '0').replace(/0$/, '');
  return `${whole}.${fractionText}%`;
}
