import type { TicketCriteria, TicketListQuery } from '../list-search';

export const ticketKeys = {
  all: ['tickets'] as const,
  lists: () => [...ticketKeys.all, 'list'] as const,
  list: (query: TicketListQuery) => [...ticketKeys.lists(), query] as const,
  count: (criteria: TicketCriteria) => [...ticketKeys.lists(), 'count', criteria] as const,
  search: (text: string) => [...ticketKeys.lists(), 'search', text] as const,
  queues: () => [...ticketKeys.lists(), 'queues'] as const,
  /** Apart from the lists: a change to a ticket does not change a view. */
  savedViews: () => [...ticketKeys.all, 'saved-views'] as const,
  details: () => [...ticketKeys.all, 'detail'] as const,
  /** Everything about one ticket, including its messages and activity. */
  detail: (id: string) => [...ticketKeys.details(), id] as const,
  ticket: (id: string) => [...ticketKeys.detail(id), 'ticket'] as const,
  comments: (id: string) => [...ticketKeys.detail(id), 'comments'] as const,
  colleagues: (id: string, search: string) => [...ticketKeys.detail(id), 'colleagues', search] as const,
  history: (id: string) => [...ticketKeys.detail(id), 'history'] as const,
};
