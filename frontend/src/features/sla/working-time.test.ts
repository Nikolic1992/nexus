import { describe, expect, it } from 'vitest';
import { formatWorkingTime } from '@/lib/format';
import type { WeekDay, WorkingPeriod } from './schemas/sla.schemas';
import { describeWeek, parseWorkingTime } from './working-time';

describe('Working time', () => {
  it.each([
    ['30 min', 30],
    ['4 h', 240],
    ['4h30min', 270],
    ['1 h 30 min', 90],
    [' 2 Hours ', 120],
    ['90m', 90],
    ['0 min', 0],
  ])('reads %s', (text, minutes) => {
    expect(parseWorkingTime(text)).toBe(minutes);
  });

  it.each(['', '30', 'h', '1.5 h', '2 days', '-4 h', '30 min 1 h'])('refuses “%s”', (text) => {
    expect(parseWorkingTime(text)).toBeUndefined();
  });

  it.each([1, 59, 60, 61, 1440, 527040])('reads what it writes: %d', (minutes) => {
    expect(parseWorkingTime(formatWorkingTime(minutes))).toBe(minutes);
  });
});

describe('A week in a line', () => {
  const on = (opensAt: string, closesAt: string, ...days: WeekDay[]): WorkingPeriod[] =>
    days.map((day) => ({ day, opensAt: `${opensAt}:00`, closesAt: `${closesAt}:00` }));

  it('joins days in a row that are alike', () => {
    const week = [
      ...on('08:00', '17:00', 'Monday', 'Tuesday', 'Wednesday', 'Friday'),
      ...on('09:00', '12:00', 'Saturday'),
    ];

    expect(describeWeek(week)).toBe('Mon–Wed 08:00–17:00 · Fri 08:00–17:00 · Sat 09:00–12:00');
  });

  it('names breaks, nights, midnight and whole days', () => {
    expect(describeWeek([...on('13:00', '17:00', 'Monday'), ...on('08:00', '12:00', 'Monday')])).toBe(
      'Mon 08:00–12:00, 13:00–17:00',
    );
    expect(describeWeek(on('22:00', '06:00', 'Sunday'))).toBe('Sun 22:00–06:00 next day');
    expect(describeWeek(on('18:00', '00:00', 'Sunday'))).toBe('Sun 18:00–00:00');
    expect(describeWeek(on('00:00', '00:00', 'Monday', 'Tuesday'))).toBe('Mon–Tue all day');
    expect(describeWeek([])).toBe('');
  });
});
