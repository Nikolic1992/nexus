import { infiniteQueryOptions, keepPreviousData, queryOptions } from '@tanstack/react-query';
import {
  fetchColleagues,
  fetchComments,
  fetchHistory,
  fetchQueues,
  fetchSavedViews,
  fetchTicket,
  fetchTickets,
} from '../api/tickets.api';
import type { TicketCriteria, TicketListQuery } from '../list-search';
import { ticketKeys } from './ticket.keys';

interface Page {
  page: number;
  pageSize: number;
  totalCount: number;
}

const nextPage = ({ page, pageSize, totalCount }: Page) =>
  page * pageSize < totalCount ? page + 1 : undefined;

/**
 * A ticket is checked again whenever it is shown, because people act on what they see. These seconds only
 * let the request that the route starts early serve the page as well.
 */
const JUST_LOADED = 5_000;

const SEARCH_RESULTS = 8;

export const ticketQueries = {
  list: (query: TicketListQuery) =>
    queryOptions({
      queryKey: ticketKeys.list(query),
      queryFn: ({ signal }) => fetchTickets(query, signal),
      placeholderData: keepPreviousData,
    }),
  /** How many tickets match at this moment. */
  count: (criteria: TicketCriteria) =>
    queryOptions({
      queryKey: ticketKeys.count(criteria),
      queryFn: ({ signal }) => fetchTickets({ ...criteria, pageSize: 1 }, signal),
      select: ({ totalCount }) => totalCount,
      staleTime: 0,
    }),
  /** The first few that match, best first. The server puts a ticket whose number was typed on top. */
  search: (text: string) =>
    queryOptions({
      queryKey: ticketKeys.search(text),
      queryFn: ({ signal }) => fetchTickets({ search: text, pageSize: SEARCH_RESULTS }, signal),
      enabled: text !== '',
      placeholderData: keepPreviousData,
    }),
  queues: () =>
    queryOptions({
      queryKey: ticketKeys.queues(),
      queryFn: ({ signal }) => fetchQueues(signal),
      staleTime: JUST_LOADED,
    }),
  savedViews: () =>
    queryOptions({
      queryKey: ticketKeys.savedViews(),
      queryFn: ({ signal }) => fetchSavedViews(signal),
    }),
  detail: (id: string) =>
    queryOptions({
      queryKey: ticketKeys.ticket(id),
      queryFn: ({ signal }) => fetchTicket(id, signal),
      staleTime: JUST_LOADED,
    }),
  /** Pages run from the newest message backwards. */
  comments: (id: string) =>
    infiniteQueryOptions({
      queryKey: ticketKeys.comments(id),
      queryFn: ({ pageParam, signal }) => fetchComments(id, pageParam, signal),
      initialPageParam: 1,
      getNextPageParam: nextPage,
      staleTime: JUST_LOADED,
    }),
  /** For mentions in internal notes. An empty search gives the first ones by name. */
  colleagues: (id: string, search: string) =>
    queryOptions({
      queryKey: ticketKeys.colleagues(id, search),
      queryFn: ({ signal }) => fetchColleagues(id, search, signal),
      placeholderData: keepPreviousData,
    }),
  history: (id: string) =>
    infiniteQueryOptions({
      queryKey: ticketKeys.history(id),
      queryFn: ({ pageParam, signal }) => fetchHistory(id, pageParam, signal),
      initialPageParam: 1,
      getNextPageParam: nextPage,
      staleTime: JUST_LOADED,
    }),
};
