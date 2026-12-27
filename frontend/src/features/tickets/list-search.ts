import { parseISO } from 'date-fns';
import { ticketPriorities, ticketStatuses } from './schemas/ticket.schemas';

export const DEFAULT_SORT = '-updatedAt';
export const DEFAULT_PAGE_SIZE = 25;
export const pageSizes = [10, 25, 50, 100] as const;

const sortFields = [
  'number',
  'subject',
  'status',
  'priority',
  'department',
  'requester',
  'assignee',
  'dueAt',
  'createdAt',
  'updatedAt',
];

/** Filters that accept several values, under the names that the address and the API share. */
export const listFilters = [
  'status',
  'priority',
  'departmentId',
  'teamId',
  'assignee',
  'categoryId',
  'tag',
] as const;
export type ListFilter = (typeof listFilters)[number];

/** Days as "2027-01-31", first and last included. The organisation's time zone decides when they begin. */
export const dateFilters = ['createdFrom', 'createdTo', 'resolvedFrom', 'resolvedTo'] as const;
export type DateFilter = (typeof dateFilters)[number];

export const views = ['all', 'mine', 'unassigned', 'watching', 'requested'] as const;
export type View = (typeof views)[number];

export type ListSearch = Readonly<Record<ListFilter, readonly string[]>> & {
  /** An empty string means no limit. */
  readonly [filter in DateFilter]: string;
} & {
  view: View;
  search: string;
  overdue: boolean;
  dueSoon: boolean;
  sort: string;
  page: number;
  pageSize: number;
};

const known: Partial<Record<ListFilter, readonly string[]>> = {
  status: ticketStatuses,
  priority: ticketPriorities,
};

/** Reads the address. Anything unknown is dropped, so an old or mistyped link still opens a list. */
export function readListSearch(params: URLSearchParams): ListSearch {
  const values = (filter: ListFilter) => {
    const allowed = known[filter];
    return [...new Set(params.getAll(filter))].filter((value) => value && (allowed?.includes(value) ?? true));
  };
  const day = (filter: DateFilter) => {
    const text = params.get(filter) ?? '';
    return isDay(text) ? text : '';
  };
  const sort = params.get('sort') ?? '';

  return {
    view: views.find((view) => view === params.get('view')) ?? 'all',
    search: params.get('search') ?? '',
    status: values('status'),
    priority: values('priority'),
    departmentId: values('departmentId'),
    teamId: values('teamId'),
    assignee: values('assignee'),
    categoryId: values('categoryId'),
    tag: values('tag'),
    createdFrom: day('createdFrom'),
    createdTo: day('createdTo'),
    resolvedFrom: day('resolvedFrom'),
    resolvedTo: day('resolvedTo'),
    overdue: params.get('overdue') === 'true',
    dueSoon: params.get('dueSoon') === 'true',
    sort: sortFields.includes(sort.replace(/^-/, '')) ? sort : DEFAULT_SORT,
    page: positiveInteger(params.get('page')) ?? 1,
    pageSize: pageSizes.find((size) => String(size) === params.get('pageSize')) ?? DEFAULT_PAGE_SIZE,
  };
}

/** Writes only what differs from the defaults, so that addresses stay short enough to read. */
export function writeListSearch(search: ListSearch): URLSearchParams {
  const params = new URLSearchParams();

  if (search.view !== 'all') params.set('view', search.view);
  if (search.search) params.set('search', search.search);
  for (const filter of listFilters) {
    for (const value of search[filter]) params.append(filter, value);
  }
  for (const filter of dateFilters) {
    if (search[filter]) params.set(filter, search[filter]);
  }
  if (search.overdue) params.set('overdue', 'true');
  if (search.dueSoon) params.set('dueSoon', 'true');
  if (search.sort !== DEFAULT_SORT) params.set('sort', search.sort);
  if (search.page > 1) params.set('page', String(search.page));
  if (search.pageSize !== DEFAULT_PAGE_SIZE) params.set('pageSize', String(search.pageSize));

  return params;
}

export function hasFilters(search: ListSearch): boolean {
  return (
    search.search !== '' ||
    search.overdue ||
    search.dueSoon ||
    listFilters.some((filter) => search[filter].length > 0) ||
    dateFilters.some((filter) => search[filter] !== '')
  );
}

/** The list with these filters, for links from other pages. */
export function ticketListPath(changes: Partial<ListSearch>): string {
  const query = writeListSearch({ ...readListSearch(new URLSearchParams()), ...changes }).toString();
  return query ? `/tickets?${query}` : '/tickets';
}

/** The query that GET /tickets understands. A view is a preset of ordinary filters. */
export function toApiQuery({ view, ...search }: ListSearch) {
  return {
    page: search.page,
    pageSize: search.pageSize,
    sort: search.sort,
    search: search.search.trim() || undefined,
    status: search.status,
    priority: search.priority,
    departmentId: search.departmentId,
    teamId: search.teamId,
    categoryId: search.categoryId,
    tag: search.tag,
    assignee: view === 'mine' ? ['me'] : view === 'unassigned' ? ['none'] : search.assignee,
    requester: view === 'requested' ? 'me' : undefined,
    watching: view === 'watching' ? true : undefined,
    overdue: search.overdue ? true : undefined,
    dueSoon: search.dueSoon ? true : undefined,
    createdFrom: search.createdFrom || undefined,
    createdTo: search.createdTo || undefined,
    resolvedFrom: search.resolvedFrom || undefined,
    resolvedTo: search.resolvedTo || undefined,
  };
}

export type TicketListQuery = ReturnType<typeof toApiQuery>;

/** A real day in the range that the API accepts. */
export function isDay(text: string): boolean {
  return /^20\d\d-\d\d-\d\d$/.test(text) && !Number.isNaN(parseISO(text).getTime());
}

function positiveInteger(text: string | null): number | undefined {
  return text !== null && /^[1-9]\d{0,5}$/.test(text) ? Number(text) : undefined;
}
