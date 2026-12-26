import { cn } from 'cn';
import { StatusBadge } from '@/components/status-badge';
import { Timestamp } from '@/components/timestamp';
import { isOverdue, priorityLabels, statusLabels } from '../labels';
import type { TicketPriority, TicketStatus } from '../schemas/ticket.schemas';

export function TicketStatusBadge({ status }: { status: TicketStatus }) {
  const { label, tone } = statusLabels[status];
  return <StatusBadge tone={tone}>{label}</StatusBadge>;
}

/** Bars like a signal meter: the level can be read without knowing the colours. */
export function PriorityMark({ priority }: { priority: TicketPriority }) {
  const { level, className } = priorityLabels[priority];

  return (
    <span className="inline-flex items-center gap-1.5 whitespace-nowrap">
      <svg aria-hidden viewBox="0 0 14 12" className={cn('h-3 w-3.5 shrink-0', className)}>
        {[1, 2, 3, 4].map((bar) => (
          <rect
            key={bar}
            x={(bar - 1) * 3.75}
            y={12 - bar * 3}
            width="2.5"
            height={bar * 3}
            rx="0.75"
            className={bar <= level ? 'fill-current' : 'fill-border'}
          />
        ))}
      </svg>
      {priority}
    </span>
  );
}

export function DueDate({ dueAt, status }: { dueAt: string | null; status: TicketStatus }) {
  if (dueAt === null) return <span className="text-muted-foreground">–</span>;

  return isOverdue({ dueAt, status }) ? (
    <span className="font-medium text-tone-danger">
      Overdue, <Timestamp value={dueAt} />
    </span>
  ) : (
    <Timestamp value={dueAt} />
  );
}
