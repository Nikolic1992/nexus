import { useSearchParams } from 'react-router';
import { pageSizes } from '@/components/data-table/page-sizes';

export interface ManagedListQuery {
  page: number;
  pageSize: number;
  /** An empty string for a list that has one order. */
  sort: string;
}

type Filters<TName extends string> = Record<TName, readonly string[]>;

/**
 * Page, order and filters of a list, kept in the address. An unknown order falls back to the first one
 * offered, and values that a filter does not know are dropped.
 */
export function useManagedList<TName extends string = never>(
  sortFields: readonly string[],
  knownFilters?: Record<TName, (value: string) => boolean>,
) {
  const [params, setParams] = useSearchParams();
  const [defaultSort = ''] = sortFields;
  const sort = params.get('sort') ?? '';
  const page = Number(params.get('page'));
  const query: ManagedListQuery = {
    page: Number.isInteger(page) && page > 0 && page < 1_000_000 ? page : 1,
    pageSize: pageSizes.find((size) => String(size) === params.get('pageSize')) ?? 25,
    sort: sortFields.some((field) => nameOf(field) === nameOf(sort)) ? sort : defaultSort,
  };
  const names = Object.keys(knownFilters ?? {}) as TName[];
  const filters = {} as Filters<TName>;
  for (const name of names) {
    filters[name] = [...new Set(params.getAll(name))].filter((value) => value && knownFilters?.[name](value));
  }

  /** Another order or filter starts again from the first page. */
  function change(
    changes: Partial<ManagedListQuery>,
    filterChanges: Partial<Filters<TName>> = {},
    options?: { replace: boolean },
  ) {
    const next = { ...query, page: 1, ...changes };
    const nextFilters: Filters<TName> = { ...filters, ...filterChanges };
    const address = new URLSearchParams();

    for (const name of names) {
      for (const value of nextFilters[name]) address.append(name, value);
    }
    if (next.sort !== defaultSort) address.set('sort', next.sort);
    if (next.page > 1) address.set('page', String(next.page));
    if (next.pageSize !== 25) address.set('pageSize', String(next.pageSize));
    setParams(address, options);
  }

  return [query, change, filters] as const;
}

function nameOf(sort: string) {
  return sort.replace(/^-/, '');
}

export const isYesOrNo = (value: string) => value === 'true' || value === 'false';
export const isText = (value: string) => value.length <= 100;

/** For filters that take one value. */
export const only = (value: string): readonly string[] => (value === '' ? [] : [value]);
