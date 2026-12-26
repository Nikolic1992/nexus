import { queryOptions } from '@tanstack/react-query';
import { fetchSystemStatus } from '../api/system.api';
import { systemKeys } from './system.keys';

export function systemStatusOptions() {
  return queryOptions({
    queryKey: systemKeys.status(),
    queryFn: ({ signal }) => fetchSystemStatus(signal),
    staleTime: 10_000,
    refetchInterval: 30_000,
  });
}
