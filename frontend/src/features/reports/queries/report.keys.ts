import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import type { Period } from '@/features/dashboard/period';
import type { Grouping } from '../api/reports.api';

export const reportKeys = {
  all: ['reports'] as const,
  service: (period: Period, groupBy: Grouping, list: ManagedListQuery) =>
    [...reportKeys.all, 'service', period, groupBy, list] as const,
  agents: (period: Period, list: ManagedListQuery) => [...reportKeys.all, 'agents', period, list] as const,
  trends: (period: Period) => [...reportKeys.all, 'trends', period] as const,
};
