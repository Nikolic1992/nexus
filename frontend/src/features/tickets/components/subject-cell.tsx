import { Link } from 'react-router';
import { Timestamp } from '@/components/timestamp';
import { isOverdue } from '../labels';
import type { TicketListItem } from '../schemas/ticket.schemas';
import { SlaCountdown } from './sla-countdown';
import { DueDate, PriorityMark, TicketStatusBadge } from './ticket-badges';

interface SubjectCellProps {
  ticket: TicketListItem;
  /** Columns that have no room. What matters most from them appears here. */
  crowdedOut: ReadonlySet<string>;
}

export function SubjectCell({ ticket, crowdedOut }: SubjectCellProps) {
  const isHere = (columnId: string) => crowdedOut.has(columnId);

  return (
    <>
      {/* The link covers the whole row, which stays one stop for the keyboard. */}
      <Link
        to={`/tickets/${ticket.id}`}
        className="line-clamp-2 font-medium outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset md:block md:truncate"
      >
        {ticket.subject}
      </Link>
      <span className="mt-0.5 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-muted-foreground">
        <span className="font-mono">{ticket.number}</span>
        {isHere('department') && <span>{ticket.department.name}</span>}
        {isHere('updatedAt') && (
          <span>
            updated <Timestamp value={ticket.updatedAt} />
          </span>
        )}
        {isHere('dueAt') && ticket.dueAt && (
          <span>
            {!isOverdue(ticket) && 'due '}
            <DueDate dueAt={ticket.dueAt} status={ticket.status} />
          </span>
        )}
      </span>
      {(isHere('status') || isHere('priority') || (isHere('slaDueAt') && ticket.sla)) && (
        <span className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
          {isHere('status') && <TicketStatusBadge status={ticket.status} />}
          {isHere('priority') && <PriorityMark priority={ticket.priority} />}
          {isHere('slaDueAt') && ticket.sla && <SlaCountdown sla={ticket.sla} withKind />}
          {isHere('assignee') && ticket.assignee && (
            <span className="text-muted-foreground">{ticket.assignee.displayName}</span>
          )}
        </span>
      )}
    </>
  );
}
