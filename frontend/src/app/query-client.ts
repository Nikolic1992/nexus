import { QueryClient } from '@tanstack/react-query';
import { ApiError, NetworkError } from '@/lib/api';

const MAX_RETRIES = 2;

/** Retry only what might succeed on a second attempt. A 4xx answer will not change by asking again. */
export function shouldRetry(failureCount: number, error: Error): boolean {
  if (failureCount >= MAX_RETRIES) return false;
  if (error instanceof NetworkError) return true;
  return error instanceof ApiError && (error.status >= 500 || error.status === 429);
}

export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        gcTime: 5 * 60_000,
        retry: shouldRetry,
      },
      // Repeating a write is only safe with an idempotency key, so each mutation has to opt in.
      mutations: { retry: false },
    },
  });
}
