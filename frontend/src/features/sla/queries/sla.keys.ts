import type { ManagedListQuery } from '@/components/managed/use-managed-list';

type Collection = 'policies' | 'business-hours' | 'rules';

export const slaKeys = {
  all: ['sla'] as const,
  list: (collection: Collection, query: ManagedListQuery) =>
    [...slaKeys.all, collection, 'list', query] as const,
  item: (collection: Collection, id: string) => [...slaKeys.all, collection, 'item', id] as const,
  runs: (ruleId: string, page: number, pageSize: number) =>
    [...slaKeys.item('rules', ruleId), 'runs', { page, pageSize }] as const,
};
