import { infiniteQueryOptions, keepPreviousData, queryOptions } from '@tanstack/react-query';
import { fetchComments, fetchHistory, fetchTicket, fetchTickets } from '../api/tickets.api';
import type { TicketListQuery } from '../list-search';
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

export const ticketQueries = {
  list: (query: TicketListQuery) =>
    queryOptions({
      queryKey: ticketKeys.list(query),
      queryFn: ({ signal }) => fetchTickets(query, signal),
      placeholderData: keepPreviousData,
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
  history: (id: string) =>
    infiniteQueryOptions({
      queryKey: ticketKeys.history(id),
      queryFn: ({ pageParam, signal }) => fetchHistory(id, pageParam, signal),
      initialPageParam: 1,
      getNextPageParam: nextPage,
      staleTime: JUST_LOADED,
    }),
};
