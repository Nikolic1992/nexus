import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import type { Period } from '@/features/dashboard/period';
import { fetchAgentReport, fetchServiceReport, fetchTrendReport, type Grouping } from '../api/reports.api';
import { reportKeys } from './report.keys';

/** The server keeps its reports for a minute, so asking more often gives the same answer. */
const SERVER_LIFETIME = 60_000;

export const reportQueries = {
  service: (period: Period, groupBy: Grouping, list: ManagedListQuery) =>
    queryOptions({
      queryKey: reportKeys.service(period, groupBy, list),
      queryFn: ({ signal }) => fetchServiceReport(period, groupBy, list, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
  agents: (period: Period, list: ManagedListQuery) =>
    queryOptions({
      queryKey: reportKeys.agents(period, list),
      queryFn: ({ signal }) => fetchAgentReport(period, list, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
  trends: (period: Period) =>
    queryOptions({
      queryKey: reportKeys.trends(period),
      queryFn: ({ signal }) => fetchTrendReport(period, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
};
