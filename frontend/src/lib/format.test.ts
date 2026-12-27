import { describe, expect, it } from 'vitest';
import { formatDays, formatDuration, formatTimeLeft, formatWorkingTime } from './format';

describe('Formatting', () => {
  it('writes days as the calendar has them, wherever the reader is', () => {
    expect(formatDays('2027-01-31')).toBe('31 Jan 2027');
    expect(formatDays('2027-01-02', '2027-01-31')).toBe('2 Jan – 31 Jan 2027');
    expect(formatDays('2026-12-28', '2027-01-03')).toBe('28 Dec 2026 – 3 Jan 2027');
  });

  it.each([
    [0, '0 minutes'],
    [1, '1 minute'],
    [89, '89 minutes'],
    [90, '1.5 hours'],
    [120, '2 hours'],
    [47 * 60, '47 hours'],
    [48 * 60, '2 days'],
    [3024, '2.1 days'],
    [30 * 24 * 60, '30 days'],
  ])('chooses a unit for %d minutes', (minutes, text) => {
    expect(formatDuration(minutes)).toBe(text);
  });

  it.each([
    [0, '0 min'],
    [60, '1 h'],
    [2430, '40 h 30 min'],
  ])('writes working time without days: %d minutes', (minutes, text) => {
    expect(formatWorkingTime(minutes)).toBe(text);
  });

  it.each([
    [0.9, '< 1 min'],
    [185, '3 h 5 min'],
    [48 * 60 - 1, '47 h 59 min'],
    [48 * 60, '2 days'],
    [52 * 60, '2 days 4 h'],
    [9 * 24 * 60 + 300, '9 days'],
  ])('gets less exact the longer a deadline is away: %d minutes', (minutes, text) => {
    expect(formatTimeLeft(minutes * 60_000)).toBe(text);
  });
});
