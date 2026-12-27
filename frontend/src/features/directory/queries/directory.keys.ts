import type { AssigneeScope, CustomerListQuery } from '../api/directory.api';

export const directoryKeys = {
  all: ['directory'] as const,
  departments: () => [...directoryKeys.all, 'departments'] as const,
  teams: () => [...directoryKeys.all, 'teams'] as const,
  categories: () => [...directoryKeys.all, 'categories'] as const,
  tags: () => [...directoryKeys.all, 'tags'] as const,
  assignees: (scope: AssigneeScope) => [...directoryKeys.all, 'assignees', scope] as const,
  customers: (query: CustomerListQuery) => [...directoryKeys.all, 'customers', query] as const,
  requesters: (search: string) => [...directoryKeys.all, 'requesters', search] as const,
};
