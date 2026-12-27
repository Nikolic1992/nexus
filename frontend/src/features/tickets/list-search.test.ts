import { describe, expect, it } from 'vitest';
import { readListSearch, toApiQuery, writeListSearch } from './list-search';

const read = (query: string) => readListSearch(new URLSearchParams(query));

describe('Ticket list address', () => {
  it('survives a round trip and leaves the defaults out', () => {
    const query =
      'view=watching&search=vpn&status=New&status=Open&tag=a&createdFrom=2027-01-01&createdTo=2027-01-31&overdue=true&dueSoon=true&sort=-priority&page=3&pageSize=50';

    expect(writeListSearch(read(query)).toString()).toBe(query);
    expect(writeListSearch(read('')).toString()).toBe('');
  });

  it('drops what the API would refuse', () => {
    const search = read(
      'view=secret&status=Open&status=Burning&sort=passwordHash&page=-2&pageSize=5000&createdFrom=2027-02-30&resolvedTo=1999-01-01&other=1',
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
