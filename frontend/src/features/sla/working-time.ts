import { type WeekDay, weekDays, type WorkingPeriod } from './schemas/sla.schemas';

export const WORKING_TIME_HINT = 'Write it like 30 min, 4 h or 1 h 30 min.';
/** The limit on the server: a year without a break. */
export const MAX_TARGET_MINUTES = 366 * 24 * 60;

/** Reads "4 h", "30min" or "1 h 30 min". Undefined for anything else, also for a number without a unit. */
export function parseWorkingTime(text: string): number | undefined {
  const match = /^(?:(\d{1,5})\s*h(?:ours?)?)?\s*(?:(\d{1,6})\s*m(?:in(?:utes?)?)?)?$/i.exec(text.trim());
  if (!match || (match[1] === undefined && match[2] === undefined)) return undefined;
  return Number(match[1] ?? 0) * 60 + Number(match[2] ?? 0);
}

/** "08:00:00" as the API writes it becomes "08:00". */
export function clockTime(time: string): string {
  return time.slice(0, 5);
}

/** "08:00–17:00", "22:00–06:00 next day" or "all day". */
export function describeHours({ opensAt, closesAt }: Pick<WorkingPeriod, 'opensAt' | 'closesAt'>): string {
  const [opens, closes] = [clockTime(opensAt), clockTime(closesAt)];
  if (opens === '00:00' && closes === '00:00') return 'all day';
  return `${opens}–${closes}${closes <= opens && closes !== '00:00' ? ' next day' : ''}`;
}

/** A week in a line. Days in a row with the same hours stand together: "Mon–Fri 08:00–17:00". */
export function describeWeek(periods: readonly WorkingPeriod[]): string {
  const groups: { first: WeekDay; last: WeekDay; hours: string }[] = [];

  for (const [index, day] of weekDays.entries()) {
    const hours = periods
      .filter((period) => period.day === day)
      .toSorted((a, b) => a.opensAt.localeCompare(b.opensAt))
      .map(describeHours)
      .join(', ');
    if (!hours) continue;
    const previous = groups.at(-1);
    if (previous?.hours === hours && previous.last === weekDays[index - 1]) previous.last = day;
    else groups.push({ first: day, last: day, hours });
  }

  return groups
    .map(
      ({ first, last, hours }) =>
        `${first.slice(0, 3)}${first === last ? '' : `–${last.slice(0, 3)}`} ${hours}`,
    )
    .join(' · ');
}
