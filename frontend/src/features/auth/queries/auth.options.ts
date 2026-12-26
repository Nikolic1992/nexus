import { queryOptions } from '@tanstack/react-query';
import type { CurrentUser } from '../schemas/auth.schemas';
import { authKeys } from './auth.keys';
import { refreshSession } from '../session-refresh';

export interface SessionState {
  user: CurrentUser | null;
  /** True when the session ended by itself, as opposed to the user signing out. */
  expired: boolean;
}

/**
 * Who is signed in. The first read restores the session from the refresh cookie. After that, only
 * signing in, signing out and token renewal change it, so it never goes stale on its own.
 */
export function sessionOptions() {
  return queryOptions({
    queryKey: authKeys.session(),
    queryFn: async (): Promise<SessionState> => ({
      user: (await refreshSession())?.user ?? null,
      expired: false,
    }),
    staleTime: 'static',
    gcTime: Infinity,
  });
}
