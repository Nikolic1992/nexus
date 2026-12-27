import { apiRequest } from '@/lib/api';
import { type Period, toPeriodQuery } from '../period';
import {
  activitySchema,
  breakdownsSchema,
  performanceSchema,
  summarySchema,
  trendsSchema,
  workloadSchema,
} from '../schemas/dashboard.schemas';

export function fetchSummary(period: Period, signal: AbortSignal) {
  return apiRequest('/dashboard/summary', { schema: summarySchema, query: toPeriodQuery(period), signal });
}

export function fetchTrends(period: Period, signal: AbortSignal) {
  return apiRequest('/dashboard/trends', { schema: trendsSchema, query: toPeriodQuery(period), signal });
}

export function fetchBreakdowns(period: Period, signal: AbortSignal) {
  return apiRequest('/dashboard/breakdowns', {
    schema: breakdownsSchema,
    query: toPeriodQuery(period),
    signal,
  });
}

export function fetchPerformance(period: Period, signal: AbortSignal) {
  return apiRequest('/dashboard/performance', {
    schema: performanceSchema,
    query: toPeriodQuery(period),
    signal,
  });
}

export function fetchWorkload(signal: AbortSignal) {
  return apiRequest('/dashboard/workload', { schema: workloadSchema, signal });
}

export function fetchLatestActivity(signal: AbortSignal) {
  return apiRequest('/dashboard/activity', { schema: activitySchema, signal });
}
