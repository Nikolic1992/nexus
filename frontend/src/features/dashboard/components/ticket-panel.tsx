import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { SlaCountdown } from '@/features/tickets/components/sla-countdown';
import { DueDate, PriorityMark, TicketStatusBadge } from '@/features/tickets/components/ticket-badges';
import { type ListSearch, readListSearch, ticketListPath, toApiQuery } from '@/features/tickets/list-search';
import { ticketQueries } from '@/features/tickets/queries/ticket.options';
import type { TicketListItem } from '@/features/tickets/schemas/ticket.schemas';
import { slaKindLabels } from '@/features/tickets/sla';
import { Panel, PanelBody, PanelEmpty } from './panel';

const SHOWN = 5;

interface TicketPanelProps {
  title: string;
  description: string;
  /** The same filters and order as the list that "View all" opens, of which this is the beginning. */
  search: Partial<ListSearch>;
  emptyText: string;
  /** What is shown at the end of each line. */
  detail: 'status' | 'assignee' | 'dueDate' | 'sla';
  className?: string;
}

export function TicketPanel({ title, description, search, emptyText, detail, className }: TicketPanelProps) {
  const query = useQuery(
    ticketQueries.list(toApiQuery({ ...readListSearch(new URLSearchParams()), ...search, pageSize: SHOWN })),
  );
  const total = query.data?.totalCount ?? 0;

  return (
    <Panel
      title={title}
      description={description}
      className={className}
      action={
        total > 0 && (
          <Link
            to={ticketListPath(search)}
            aria-label={`View all ${total} tickets: ${title}`}
            className="shrink-0 rounded-sm text-sm font-medium text-primary underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
          >
            View all {total.toLocaleString('en-GB')}
          </Link>
        )
      }
    >
      <PanelBody query={query} loadingLabel={`Loading ${title}`}>
        {({ items }) =>
          items.length === 0 ? (
            <PanelEmpty>{emptyText}</PanelEmpty>
          ) : (
            <ul className="divide-y border-t">
              {items.map((ticket) => (
                <li key={ticket.id} className="relative px-4 py-2 hover:bg-muted/60">
                  <Link
                    to={`/tickets/${ticket.id}`}
                    className="block truncate text-sm font-medium outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset"
                  >
                    {ticket.subject}
                  </Link>
                  <div className="mt-1 flex items-center justify-between gap-3 text-xs text-muted-foreground">
                    <span className="flex min-w-0 items-center gap-3">
                      <PriorityMark priority={ticket.priority} />
                      <span className="font-mono">{ticket.number}</span>
                    </span>
                    <span className="truncate">
                      <Detail ticket={ticket} kind={detail} />
                    </span>
                  </div>
                </li>
              ))}
            </ul>
          )
        }
      </PanelBody>
    </Panel>
  );
}

function Detail({ ticket, kind }: { ticket: TicketListItem; kind: TicketPanelProps['detail'] }) {
  switch (kind) {
    case 'status':
      return <TicketStatusBadge status={ticket.status} />;
    case 'assignee':
      return ticket.assignee?.displayName ?? 'Unassigned';
    case 'dueDate':
      return <DueDate dueAt={ticket.dueAt} status={ticket.status} />;
    case 'sla':
      return (
        ticket.sla && (
          <span className="flex min-w-0 items-center gap-3">
            {/* The countdown says it as well, to those who cannot see this. */}
            <span aria-hidden className="max-sm:hidden">
              {slaKindLabels[ticket.sla.kind]}
            </span>
            <SlaCountdown sla={ticket.sla} withKind />
          </span>
        )
      );
  }
}
