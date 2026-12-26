import { useQuery } from '@tanstack/react-query';
import { useParams } from 'react-router';
import { ticketQueries } from '../queries/ticket.options';

/** The ticket's number, once the page has loaded it. The address holds only the identifier. */
export function TicketCrumb() {
  const { ticketId = '' } = useParams();
  const { data } = useQuery({ ...ticketQueries.detail(ticketId), enabled: false });
  return data ? <span className="font-mono font-normal">{data.number}</span> : 'Ticket';
}
