import { ApiError, setAccessToken } from '@/lib/api';
import { postRefresh } from './api/auth.api';
import type { Session } from './schemas/auth.schemas';

const LOCK_NAME = 'nexus.session';
const REFRESH_TIMEOUT_MS = 15_000;

let refreshing: Promise<Session | null> | undefined;

/**
 * Exchanges the refresh cookie for a session, or resolves with null when there is none. Callers in this
 * tab share one request. Other tabs wait their turn, because each cookie value works only once.
 */
export function refreshSession(): Promise<Session | null> {
  refreshing ??= exclusively(requestRefresh).finally(() => {
    refreshing = undefined;
  });
  return refreshing;
}

async function requestRefresh(): Promise<Session | null> {
  try {
    const session = await postRefresh(AbortSignal.timeout(REFRESH_TIMEOUT_MS));
    setAccessToken(session.accessToken);
    return session;
  } catch (error) {
    // Only a refusal means "signed out". An outage must not send everyone to the sign-in page.
    if (error instanceof ApiError && error.status === 401) return null;
    throw error;
  }
}

/** Runs one cookie-changing request at a time across all tabs. Not re-entrant. */
export async function exclusively<T>(action: () => Promise<T>): Promise<T> {
  // Missing outside secure contexts. The server tolerates an occasional overlap (ADR 0004).
  if (!('locks' in navigator)) return action();
  return navigator.locks.request(LOCK_NAME, action);
}
