import { ApiError, NetworkError } from './errors';

const MAX_RETRIES = 2;

/** Retry only what might succeed on a second attempt. A 4xx answer will not change by asking again. */
export function shouldRetry(failureCount: number, error: Error): boolean {
  if (failureCount >= MAX_RETRIES) return false;
  if (error instanceof NetworkError) return true;
  return error instanceof ApiError && (error.status >= 500 || error.status === 429);
}
