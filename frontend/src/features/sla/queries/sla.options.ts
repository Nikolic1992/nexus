import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import {
  fetchBusinessHours,
  fetchBusinessHoursList,
  fetchPolicies,
  fetchPolicy,
  fetchRule,
  fetchRuleRuns,
  fetchRules,
} from '../api/sla.api';
import { slaKeys } from './sla.keys';

/** Enough for a selection list. No organisation has more timetables than this. */
const EVERY_ONE: ManagedListQuery = { page: 1, pageSize: 100, sort: 'name' };

export const slaQueries = {
  policies: (query: ManagedListQuery) =>
    queryOptions({
      queryKey: slaKeys.list('policies', query),
      queryFn: ({ signal }) => fetchPolicies(query, signal),
      placeholderData: keepPreviousData,
    }),
  policy: (id: string) =>
    queryOptions({
      queryKey: slaKeys.item('policies', id),
      queryFn: ({ signal }) => fetchPolicy(id, signal),
    }),
  businessHoursList: (query: ManagedListQuery = EVERY_ONE) =>
    queryOptions({
      queryKey: slaKeys.list('business-hours', query),
      queryFn: ({ signal }) => fetchBusinessHoursList(query, signal),
      placeholderData: keepPreviousData,
    }),
  businessHours: (id: string) =>
    queryOptions({
      queryKey: slaKeys.item('business-hours', id),
      queryFn: ({ signal }) => fetchBusinessHours(id, signal),
    }),
  rules: (query: ManagedListQuery) =>
    queryOptions({
      queryKey: slaKeys.list('rules', query),
      queryFn: ({ signal }) => fetchRules(query, signal),
      placeholderData: keepPreviousData,
      // They run in the background, so what they did last changes without anybody touching the page.
      staleTime: 5_000,
    }),
  rule: (id: string) =>
    queryOptions({
      queryKey: slaKeys.item('rules', id),
      queryFn: ({ signal }) => fetchRule(id, signal),
    }),
  ruleRuns: (id: string, page: number, pageSize: number) =>
    queryOptions({
      queryKey: slaKeys.runs(id, page, pageSize),
      queryFn: ({ signal }) => fetchRuleRuns(id, page, pageSize, signal),
      placeholderData: keepPreviousData,
      staleTime: 5_000,
    }),
};
