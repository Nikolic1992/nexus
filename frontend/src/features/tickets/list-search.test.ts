import { describe, expect, it } from 'vitest';
import {
  criteriaKey,
  fromSavedView,
  hasFilters,
  readListSearch,
  toApiQuery,
  toCriteria,
  writeListSearch,
} from './list-search';
import { type SavedCriteria, savedViewSchema } from './schemas/ticket.schemas';

const read = (query: string) => readListSearch(new URLSearchParams(query));

describe('Ticket list address', () => {
  it('survives a round trip and leaves the defaults out', () => {
    const query =
      'view=watching&search=vpn&status=New&status=Open&tag=a&sla=Breached&sla=AtRisk&createdFrom=2027-01-01&createdTo=2027-01-31&overdue=true&dueSoon=true&sort=-priority&page=3&pageSize=50';

    expect(writeListSearch(read(query)).toString()).toBe(query);
    expect(writeListSearch(read('')).toString()).toBe('');
  });

  it('drops what the API would refuse', () => {
    const search = read(
      'view=secret&status=Open&status=Burning&sla=Late&sort=passwordHash&page=-2&pageSize=5000&createdFrom=2027-02-30&resolvedTo=1999-01-01&other=1',
    );

    expect(writeListSearch(search).toString()).toBe('status=Open');
  });

  it('turns a view into ordinary filters', () => {
    expect(toApiQuery(read('view=mine&assignee=someone')).assignee).toEqual(['me']);
    expect(toApiQuery(read('view=unassigned')).assignee).toEqual(['none']);
    expect(toApiQuery(read('view=requested')).requester).toBe('me');
    expect(toApiQuery(read('view=watching')).watching).toBe(true);
  });
});

/** What the server returns for a stored filter: every field, also those that are not set. */
function stored(filter: Partial<SavedCriteria>): SavedCriteria {
  const view = savedViewSchema.parse({ id: '1', name: 'x', sort: null, filter });
  if (!view.filter) throw new Error('The filter is not valid.');
  return view.filter;
}

describe('Saved view', () => {
  it.each([
    '',
    'view=mine&status=Open&status=New&sort=-priority',
    'view=unassigned&priority=High',
    'view=watching&assignee=agent-2',
    'view=requested&overdue=true',
    'sla=Breached&sla=Paused&sort=slaDueAt',
    'search=vpn&departmentId=a&departmentId=b&teamId=none&assignee=none&assignee=x&categoryId=c&tag=d',
    'createdFrom=2027-01-01&createdTo=2027-01-31&resolvedFrom=2027-02-01&resolvedTo=2027-02-28&dueSoon=true',
  ])('opens the same list as it was saved from: %s', (query) => {
    const search = read(query);

    const opened = fromSavedView(
      stored(JSON.parse(JSON.stringify(toCriteria(search))) as SavedCriteria),
      search.sort,
    );

    expect(opened && writeListSearch(opened).toString()).toBe(query);
  });

  it('is not opened when this page cannot show one of its filters', () => {
    expect(fromSavedView(stored({ requester: 'somebody-else' }), null)).toBeUndefined();
    expect(fromSavedView(stored({ requester: 'me', watching: true }), null)).toBeUndefined();
    expect(fromSavedView(stored({ requester: 'me' }), null)).toMatchObject({ view: 'requested' });
  });

  it('has no filter when the server or this version does not know it any more', () => {
    const view = (filter: unknown) =>
      savedViewSchema.parse({ id: '1', name: 'x', sort: null, filter }).filter;

    expect(view(null)).toBeNull();
    expect(view({ status: ['Burning'] })).toBeNull();
    expect(view({ sla: ['Late'] })).toBeNull();
    expect(view({ colour: 'red' })).toBeNull();
  });

  it('is part of the address, but not a filter', () => {
    const search = read('saved=view-1');

    expect(writeListSearch(search).toString()).toBe('saved=view-1');
    expect(hasFilters(search)).toBe(false);
    expect(toApiQuery(search)).not.toHaveProperty('saved');
  });

  it('compares filters by what they select', () => {
    const key = (query: string) => criteriaKey(toCriteria(read(query)));

    expect(key('status=Open&status=New&page=3&sort=subject')).toBe(key('status=New&status=Open'));
    expect(key('assignee=none')).toBe(key('view=unassigned'));
    expect(key('overdue=true')).not.toBe(key(''));
  });
});
