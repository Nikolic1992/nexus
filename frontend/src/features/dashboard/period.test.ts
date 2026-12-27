import { describe, expect, it } from 'vitest';
import { previousTitle, readPeriod, toPeriodQuery, writePeriod } from './period';

const read = (query: string) => readPeriod(new URLSearchParams(query));

describe('Period in the address', () => {
  it.each(['', 'range=today', 'range=7d', 'range=90d', 'from=2026-12-01&to=2027-01-31'])(
    'survives a round trip: %s',
    (query) => {
      expect(writePeriod(read(query)).toString()).toBe(query);
    },
  );

  it.each([
    'range=century',
    'from=2027-01-31',
    'from=2027-01-31&to=2027-01-01',
    'from=2027-02-30&to=2027-03-02',
    'from=2025-01-01&to=2026-12-31',
    'from=yesterday&to=today',
  ])('shows 30 days when it makes no sense: %s', (query) => {
    expect(read(query)).toEqual({ preset: '30d' });
  });

  it('is what the API expects', () => {
    expect(toPeriodQuery(read('range=7d'))).toEqual({ range: 'Last7Days' });
    expect(toPeriodQuery(read('from=2027-01-01&to=2027-01-31'))).toEqual({
      range: 'Custom',
      from: '2027-01-01',
      to: '2027-01-31',
    });
  });

  it('names what the figures are compared with', () => {
    expect(previousTitle(read('range=today'))).toBe('by this time yesterday');
    expect(previousTitle(read('range=90d'))).toBe('in the previous 90 days');
    // Spring and autumn clock changes do not change how many days there are.
    expect(previousTitle(read('from=2027-03-20&to=2027-04-02'))).toBe('in the previous 14 days');
    expect(previousTitle(read('from=2027-03-28&to=2027-03-28'))).toBe('on the day before');
  });
});
