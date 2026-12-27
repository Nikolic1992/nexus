import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import { type Period, toPeriodQuery } from '@/features/dashboard/period';
import { apiRequest } from '@/lib/api';
import { agentReportSchema, serviceReportSchema, trendReportSchema } from '../schemas/report.schemas';

export type Grouping = 'Department' | 'Team' | 'Category';

export function fetchServiceReport(
  period: Period,
  groupBy: Grouping,
  list: ManagedListQuery,
  signal: AbortSignal,
) {
  return apiRequest('/reports/service', {
    schema: serviceReportSchema,
    query: { ...toPeriodQuery(period), groupBy, ...list },
    signal,
  });
}

export function fetchAgentReport(period: Period, list: ManagedListQuery, signal: AbortSignal) {
  return apiRequest('/reports/agents', {
    schema: agentReportSchema,
    query: { ...toPeriodQuery(period), ...list },
    signal,
  });
}

export function fetchTrendReport(period: Period, signal: AbortSignal) {
  return apiRequest('/reports/trends', { schema: trendReportSchema, query: toPeriodQuery(period), signal });
}
