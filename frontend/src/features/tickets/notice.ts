import { useLocation } from 'react-router';
import { z } from '@/lib/zod';

const stateSchema = z.object({ notice: z.string() });

/** A message for the page that a command leads to, such as "NEX-000128 was deleted." */
export function withNotice(notice: string) {
  return { state: { notice } };
}

export function useNotice(): string | undefined {
  const state = stateSchema.safeParse(useLocation().state);
  return state.success ? state.data.notice : undefined;
}
