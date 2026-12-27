import { format, parseISO } from 'date-fns';
import { durationUnit, formatDays } from '@/lib/format';
import type { DashboardTrends, TrendPoint } from './schemas/dashboard.schemas';

/** One step of any series over time. */
export type Step = Pick<TrendPoint, 'from' | 'to' | 'startsAt'>;

export type Axis = Pick<DashboardTrends, 'bucketSize' | 'period'>;

/** Hours are shown as they were in the organisation, not where the reader is. */
function hour({ startsAt }: Step, timeZone: string): string {
  return new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit', timeZone }).format(
    new Date(startsAt),
  );
}

/** Short enough for the axis. */
export function bucketTick(point: Step, { bucketSize, period }: Axis): string {
  if (bucketSize === 'Hour') return hour(point, period.timeZone);
  return format(parseISO(point.from), bucketSize === 'Month' ? 'MMM yyyy' : 'd MMM');
}

/** Complete, for tooltips and tables. */
export function bucketTitle(point: Step, { bucketSize, period }: Axis): string {
  if (bucketSize === 'Hour') return `${formatDays(point.from)}, ${hour(point, period.timeZone)}`;
  return formatDays(point.from, point.to);
}

export const bucketWords = { Hour: 'hour', Day: 'day', Week: 'week', Month: 'month' } as const;

/** One unit for all average times: the one that suits the longest. */
export function averageUnit({ points }: DashboardTrends) {
  return durationUnit(Math.max(...points.map((point) => point.averageResolutionMinutes ?? 0)));
}
