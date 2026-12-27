import { useSearchParams } from 'react-router';
import { pageSizes } from '@/components/data-table/page-sizes';
import type { ManagedListQuery } from './api/sla.api';

/** Page and order of a list, kept in the address. An unknown order falls back to the first one offered. */
export function useManagedList(sortFields: readonly [string, ...string[]]) {
  const [params, setParams] = useSearchParams();
  const sort = params.get('sort') ?? '';
  const page = Number(params.get('page'));
  const query: ManagedListQuery = {
    page: Number.isInteger(page) && page > 0 && page < 1_000_000 ? page : 1,
    pageSize: pageSizes.find((size) => String(size) === params.get('pageSize')) ?? 25,
    sort: sortFields.includes(sort.replace(/^-/, '')) ? sort : sortFields[0],
  };

  function change(changes: Partial<ManagedListQuery>) {
    const next = { ...query, page: 1, ...changes };
    setParams({
      ...(next.sort !== sortFields[0] && { sort: next.sort }),
      ...(next.page > 1 && { page: String(next.page) }),
      ...(next.pageSize !== 25 && { pageSize: String(next.pageSize) }),
    });
  }

  return [query, change] as const;
}
