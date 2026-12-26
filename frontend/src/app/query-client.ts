import { QueryClient } from '@tanstack/react-query';
import { shouldRetry } from '@/lib/api';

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
