import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import { postRetry } from '../api/operations.api';
import { operationsKeys } from '../queries/operations.keys';

export function retryWorkOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (ids: readonly string[]) => postRetry(ids),
    // Also after a failure: somebody else may have been faster.
    onSettled: () => queryClient.invalidateQueries({ queryKey: operationsKeys.failedWork() }),
  });
}
