import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import {
  type AssigneeScope,
  type CustomerListQuery,
  fetchAssignees,
  fetchCategories,
  fetchCustomers,
  fetchDepartments,
  fetchRequesters,
  fetchTags,
  fetchTeams,
} from '../api/directory.api';
import { directoryKeys } from './directory.keys';

const RARELY_CHANGES = 5 * 60_000;

/** The people, departments and labels that forms and filters offer. */
export const directoryQueries = {
  departments: () =>
    queryOptions({
      queryKey: directoryKeys.departments(),
      queryFn: ({ signal }) => fetchDepartments(signal),
      staleTime: RARELY_CHANGES,
    }),
  teams: () =>
    queryOptions({
      queryKey: directoryKeys.teams(),
      queryFn: ({ signal }) => fetchTeams(signal),
      staleTime: RARELY_CHANGES,
    }),
  categories: () =>
    queryOptions({
      queryKey: directoryKeys.categories(),
      queryFn: ({ signal }) => fetchCategories(signal),
      staleTime: RARELY_CHANGES,
    }),
  tags: () => queryOptions({ queryKey: directoryKeys.tags(), queryFn: ({ signal }) => fetchTags(signal) }),
  assignees: (scope: AssigneeScope = {}) =>
    queryOptions({
      queryKey: directoryKeys.assignees(scope),
      queryFn: ({ signal }) => fetchAssignees(scope, signal),
    }),
  customers: (query: CustomerListQuery) =>
    queryOptions({
      queryKey: directoryKeys.customers(query),
      queryFn: ({ signal }) => fetchCustomers(query, signal),
      placeholderData: keepPreviousData,
    }),
  /** The server answers from two characters on. */
  requesters: (search: string) =>
    queryOptions({
      queryKey: directoryKeys.requesters(search),
      queryFn: ({ signal }) => fetchRequesters(search, signal),
      enabled: search.length >= 2,
      placeholderData: keepPreviousData,
    }),
};
