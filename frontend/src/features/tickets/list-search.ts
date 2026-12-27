import { parseISO } from 'date-fns';
import { pageSizes } from '@/components/data-table/page-sizes';
import { isIdentifier } from '@/lib/identifier';
import {
  criteriaSchema,
  type SavedCriteria,
  slaStates,
  ticketPriorities,
  type TicketQueue,
  ticketStatuses,
} from './schemas/ticket.schemas';

export const DEFAULT_SORT = '-updatedAt';
export const DEFAULT_PAGE_SIZE = 25;

const sortFields = [
  'number',
  'subject',
  'status',
  'priority',
  'department',
  'requester',
  'assignee',
  'dueAt',
  'slaDueAt',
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
  'sla',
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
  /** The identifier of one person. An empty string means everybody. */
  requester: string;
  overdue: boolean;
  dueSoon: boolean;
  sort: string;
  page: number;
  pageSize: number;
  /** The saved view that these filters came from. An empty string means none. */
  saved: string;
};

const known: Partial<Record<ListFilter, readonly string[]>> = {
  status: ticketStatuses,
  priority: ticketPriorities,
  sla: slaStates,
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
  const requester = params.get('requester') ?? '';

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
    sla: values('sla'),
    createdFrom: day('createdFrom'),
    createdTo: day('createdTo'),
    resolvedFrom: day('resolvedFrom'),
    resolvedTo: day('resolvedTo'),
    requester: isIdentifier(requester) ? requester : '',
    overdue: params.get('overdue') === 'true',
    dueSoon: params.get('dueSoon') === 'true',
    sort: sortFields.includes(sort.replace(/^-/, '')) ? sort : DEFAULT_SORT,
    page: positiveInteger(params.get('page')) ?? 1,
    pageSize: pageSizes.find((size) => String(size) === params.get('pageSize')) ?? DEFAULT_PAGE_SIZE,
    saved: params.get('saved') ?? '',
  };
}

/** Writes only what differs from the defaults, so that addresses stay short enough to read. */
export function writeListSearch(search: ListSearch): URLSearchParams {
  const params = new URLSearchParams();

  if (search.saved) params.set('saved', search.saved);
  if (search.view !== 'all') params.set('view', search.view);
  if (search.search) params.set('search', search.search);
  for (const filter of listFilters) {
    for (const value of search[filter]) params.append(filter, value);
  }
  for (const filter of dateFilters) {
    if (search[filter]) params.set(filter, search[filter]);
  }
  if (search.requester) params.set('requester', search.requester);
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
    search.requester !== '' ||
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

/** The tickets of a queue: those of one team, or those of a department that no team has yet. */
export function queueSearch({ department, team }: Pick<TicketQueue, 'department' | 'team'>) {
  return team ? { teamId: [team.id] } : { departmentId: [department.id], teamId: ['none'] };
}

/** The query that GET /tickets understands. */
export function toApiQuery(search: ListSearch) {
  return { page: search.page, pageSize: search.pageSize, sort: search.sort, ...toCriteria(search) };
}

/**
 * Which tickets the list shows, whatever page and order. The export, bulk changes and saved views send
 * the same, so they mean the same tickets. A view is a preset of ordinary filters.
 */
export function toCriteria({ view, ...search }: ListSearch) {
  return {
    search: search.search.trim() || undefined,
    status: search.status,
    priority: search.priority,
    departmentId: search.departmentId,
    teamId: search.teamId,
    categoryId: search.categoryId,
    tag: search.tag,
    sla: search.sla,
    assignee: view === 'mine' ? ['me'] : view === 'unassigned' ? ['none'] : search.assignee,
    requester: view === 'requested' ? 'me' : search.requester || undefined,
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
export type TicketCriteria = ReturnType<typeof toCriteria>;

/**
 * The list that a saved view describes, or nothing when this page has no way to show one of its filters.
 * Leaving that filter out would show other tickets than the name promises.
 */
export function fromSavedView(filter: SavedCriteria, sort: string | null): ListSearch | undefined {
  const view = filter.watching
    ? 'watching'
    : filter.requester === 'me'
      ? 'requested'
      : isOnly(filter.assignee, 'me')
        ? 'mine'
        : isOnly(filter.assignee, 'none')
          ? 'unassigned'
          : 'all';
  const search: ListSearch = {
    ...readListSearch(new URLSearchParams()),
    view,
    search: filter.search ?? '',
    status: filter.status,
    priority: filter.priority,
    departmentId: filter.departmentId,
    teamId: filter.teamId,
    categoryId: filter.categoryId,
    tag: filter.tag,
    sla: filter.sla,
    assignee: view === 'mine' || view === 'unassigned' ? [] : filter.assignee,
    requester: isIdentifier(filter.requester ?? '') ? (filter.requester ?? '') : '',
    overdue: filter.overdue,
    dueSoon: filter.dueSoon,
    createdFrom: filter.createdFrom ?? '',
    createdTo: filter.createdTo ?? '',
    resolvedFrom: filter.resolvedFrom ?? '',
    resolvedTo: filter.resolvedTo ?? '',
    sort: sort ?? DEFAULT_SORT,
  };
  const shown = criteriaSchema.parse(toCriteria(search));
  const wanted = criteriaSchema.parse(filter);

  return criteriaKey(shown) === criteriaKey(wanted) ? search : undefined;
}

/** Equal for filters that select the same tickets. */
export function criteriaKey(criteria: TicketCriteria | SavedCriteria): string {
  return JSON.stringify(
    Object.entries(criteria)
      .filter(([, value]) => value !== undefined && value !== null && value !== false && value !== '')
      .map(([name, value]) => [name, Array.isArray(value) ? value.toSorted() : value] as const)
      .filter(([, value]) => !Array.isArray(value) || value.length > 0)
      .toSorted(([a], [b]) => a.localeCompare(b)),
  );
}

function isOnly(values: readonly string[], value: string) {
  return values.length === 1 && values[0] === value;
}

/** A real day in the range that the API accepts. */
export function isDay(text: string): boolean {
  return /^20\d\d-\d\d-\d\d$/.test(text) && !Number.isNaN(parseISO(text).getTime());
}

function positiveInteger(text: string | null): number | undefined {
  return text !== null && /^[1-9]\d{0,5}$/.test(text) ? Number(text) : undefined;
}
