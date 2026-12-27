import type { SlaCount } from './schemas/dashboard.schemas';

/** Rounded down, so that only a period without any miss is called 100%. Null when nothing was decided. */
export function shareOf({ met, missed }: SlaCount): number | null {
  return met + missed === 0 ? null : Math.floor((100 * met) / (met + missed));
}

export function complianceOf(count: SlaCount): string {
  const share = shareOf(count);
  return share === null ? '–' : `${share}%`;
}
