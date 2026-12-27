import { differenceInCalendarDays, parseISO } from 'date-fns';
import { isDay } from '@/features/tickets/list-search';

export const presets = [
  { value: 'today', label: 'Today', range: 'Today' },
  { value: '7d', label: '7 days', range: 'Last7Days' },
  { value: '30d', label: '30 days', range: 'Last30Days' },
  { value: '90d', label: '90 days', range: 'Last90Days' },
] as const;

export type Preset = (typeof presets)[number]['value'];

/** Which days the reports cover. The server knows on which date "today" falls in the organisation. */
export type Period =
  { readonly preset: Preset } | { readonly preset: 'custom'; readonly from: string; readonly to: string };

export const DEFAULT_PERIOD: Period = { preset: '30d' };
export const MAX_DAYS = 366;

export function countDays(from: string, to: string): number {
  return differenceInCalendarDays(parseISO(to), parseISO(from)) + 1;
}

/** Reads the address. Anything that makes no sense gives the default, so an old link still opens. */
export function readPeriod(params: URLSearchParams): Period {
  const [from, to] = [params.get('from') ?? '', params.get('to') ?? ''];
  if (isDay(from) && isDay(to) && countDays(from, to) >= 1 && countDays(from, to) <= MAX_DAYS) {
    return { preset: 'custom', from, to };
  }

  const preset = presets.find(({ value }) => value === params.get('range'));
  return preset ? { preset: preset.value } : DEFAULT_PERIOD;
}

export function writePeriod(period: Period): URLSearchParams {
  if (period.preset === 'custom') return new URLSearchParams({ from: period.from, to: period.to });
  return new URLSearchParams(period.preset === '30d' ? {} : { range: period.preset });
}

export function toPeriodQuery(period: Period) {
  return period.preset === 'custom'
    ? { range: 'Custom', from: period.from, to: period.to }
    : { range: presets.find(({ value }) => value === period.preset)?.range };
}

export function periodTitle(period: Period): string {
  switch (period.preset) {
    case 'today':
      return 'Today';
    case 'custom':
      return 'Chosen period';
    default:
      return `Last ${presets.find(({ value }) => value === period.preset)?.label ?? ''}`;
  }
}

/** Follows an earlier figure, as in "3 in the previous 30 days". */
export function previousTitle(period: Period): string {
  if (period.preset === 'today') return 'by this time yesterday';
  const days =
    period.preset === 'custom' ? countDays(period.from, period.to) : Number.parseInt(period.preset, 10);
  return days === 1 ? 'on the day before' : `in the previous ${days} days`;
}

/** "Europe/Belgrade" becomes "Belgrade". */
export function placeOf(timeZone: string): string {
  return timeZone.split('/').at(-1)?.replaceAll('_', ' ') ?? timeZone;
}
