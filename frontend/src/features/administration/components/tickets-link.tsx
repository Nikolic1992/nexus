import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { type ListSearch, ticketListPath } from '@/features/tickets/list-search';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';

/** Leads to the open tickets that a warning speaks of. */
export function OpenTicketsLink({ search, children }: { search: Partial<ListSearch>; children: ReactNode }) {
  return (
    <Link
      to={ticketListPath({ ...search, status: unfinishedStatuses })}
      className="rounded-sm font-medium underline underline-offset-4 outline-none focus-visible:ring-2 focus-visible:ring-ring"
    >
      {children}
    </Link>
  );
}
