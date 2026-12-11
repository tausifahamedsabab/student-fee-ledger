import { describe, expect, it } from 'vitest';
import { normalizeBaseUrl, resolveApiBaseUrl } from './env';

describe('normalizeBaseUrl', () => {
  it('appends /api to a bare origin', () => {
    expect(normalizeBaseUrl('https://api.example.com')).toBe('https://api.example.com/api');
  });

  it('keeps an existing /api suffix', () => {
    expect(normalizeBaseUrl('https://api.example.com/api')).toBe('https://api.example.com/api');
  });

  it('strips trailing slashes before normalising', () => {
    expect(normalizeBaseUrl('https://api.example.com/')).toBe('https://api.example.com/api');
    expect(normalizeBaseUrl('https://api.example.com/api///')).toBe('https://api.example.com/api');
  });
});

describe('resolveApiBaseUrl', () => {
  it('falls back to the relative /api path when unset or blank', () => {
    expect(resolveApiBaseUrl(undefined)).toBe('/api');
    expect(resolveApiBaseUrl('')).toBe('/api');
    expect(resolveApiBaseUrl('   ')).toBe('/api');
  });

  it('trims whitespace around the configured value', () => {
    expect(resolveApiBaseUrl('  https://api.example.com  ')).toBe('https://api.example.com/api');
  });

  it('accepts an origin that already includes /api', () => {
    expect(resolveApiBaseUrl('https://api.example.com/api')).toBe('https://api.example.com/api');
  });
});
