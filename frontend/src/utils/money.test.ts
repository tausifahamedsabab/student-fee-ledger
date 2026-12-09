import { describe, expect, it } from 'vitest';
import {
  basisPointsToPercentNumber,
  discountTaka,
  formatDiscountPercent,
  formatTaka,
  parsePercentToBasisPoints,
  parseTakaInput,
  sumTaka,
} from './money';

describe('money (integer Taka only)', () => {
  it('formats whole Taka with lakh grouping', () => {
    expect(formatTaka(1250000)).toBe('৳12,50,000');
    expect(formatTaka(0)).toBe('৳0');
    expect(formatTaka(-1200)).toBe('-৳1,200');
  });

  it('parses whole-Taka input and rejects decimals/overflow', () => {
    expect(parseTakaInput('1,500')).toBe(1500);
    expect(parseTakaInput('12.5')).toBeNull();
    expect(parseTakaInput('')).toBeNull();
    expect(parseTakaInput('99999999999999999999')).toBeNull();
  });

  it('sums integer Taka', () => {
    expect(sumTaka([100, 250, 50])).toBe(400);
    expect(sumTaka([])).toBe(0);
  });

  it('discounts with half-away-from-zero rounding (no bankers rounding)', () => {
    expect(discountTaka(999, 1250)).toBe(125); // 12.50% of 999 = 124.875 -> 125
    expect(discountTaka(250, 500)).toBe(13); // 5% of 250 = 12.5 -> 13 (banker's would give 12)
    expect(discountTaka(1, 5000)).toBe(1); // 0.5 -> 1
    expect(discountTaka(2500, 1000)).toBe(250);
  });

  it('parses percents to integer basis points without floats', () => {
    expect(parsePercentToBasisPoints('12.50%')).toBe(1250);
    expect(parsePercentToBasisPoints('0.1')).toBe(10);
    expect(parsePercentToBasisPoints('100')).toBe(10000);
    expect(parsePercentToBasisPoints('101')).toBeNull();
    expect(parsePercentToBasisPoints('12.345')).toBeNull();
    expect(basisPointsToPercentNumber(1250)).toBe(12.5);
  });

  it('formats backend discount percents', () => {
    expect(formatDiscountPercent(12.5)).toBe('12.5%');
    expect(formatDiscountPercent(10)).toBe('10%');
  });
});
