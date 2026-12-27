import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import {
  fetchBreakdowns,
  fetchLatestActivity,
  fetchPerformance,
  fetchSummary,
  fetchTrends,
  fetchWorkload,
} from '../api/dashboard.api';
import type { Period } from '../period';
import { dashboardKeys } from './dashboard.keys';

/** The server keeps its reports for a minute, so asking more often gives the same answer. */
const SERVER_LIFETIME = 60_000;

/** While another period loads, the previous charts stay in place, faded. */
export const dashboardQueries = {
  summary: (period: Period) =>
    queryOptions({
      queryKey: dashboardKeys.summary(period),
      queryFn: ({ signal }) => fetchSummary(period, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
  trends: (period: Period) =>
    queryOptions({
      queryKey: dashboardKeys.trends(period),
      queryFn: ({ signal }) => fetchTrends(period, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
  breakdowns: (period: Period) =>
    queryOptions({
      queryKey: dashboardKeys.breakdowns(period),
      queryFn: ({ signal }) => fetchBreakdowns(period, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
  performance: (period: Period) =>
    queryOptions({
      queryKey: dashboardKeys.performance(period),
      queryFn: ({ signal }) => fetchPerformance(period, signal),
      staleTime: SERVER_LIFETIME,
      placeholderData: keepPreviousData,
    }),
  workload: () =>
    queryOptions({
      queryKey: dashboardKeys.workload(),
      queryFn: ({ signal }) => fetchWorkload(signal),
      staleTime: SERVER_LIFETIME,
    }),
  /** Never cached by the server. Somebody who comes back from a ticket expects to see what they did. */
  activity: () =>
    queryOptions({
      queryKey: dashboardKeys.activity(),
      queryFn: ({ signal }) => fetchLatestActivity(signal),
      staleTime: 0,
    }),
};
