import { useInfiniteQuery } from '@tanstack/react-query';
import { ErrorState } from '@/components/error-state';
import { Timestamp } from '@/components/timestamp';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { actorName, displayValue, headlineOf } from '../activity-text';
import { ticketQueries } from '../queries/ticket.options';
import type { HistoryEntry } from '../schemas/ticket.schemas';
import { ActorAvatar } from './actor';
import { InternalLabel } from './conversation';

type Change = HistoryEntry['changes'][number];

const fieldLabels: Record<string, string> = {
  subject: 'Subject',
  description: 'Description',
  dueAt: 'Due',
  tags: 'Tags',
  category: 'Category',
  priority: 'Priority',
  status: 'Status',
  department: 'Department',
  team: 'Team',
  assignee: 'Assignee',
  attachment: 'File',
  relatedTicket: 'Ticket',
  rule: 'Rule',
  target: 'Target',
  trigger: 'Because',
  deadline: 'Deadline',
  reason: 'Reason',
};

/** Everything that happened to the ticket, newest first. */
export function Activity({ ticketId }: { ticketId: string }) {
  const { data, error, isFetching, isFetchingNextPage, hasNextPage, fetchNextPage, refetch } =
    useInfiniteQuery(ticketQueries.history(ticketId));

  if (error) return <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />;

  if (!data) {
    return (
      <div role="status" className="space-y-4">
        <span className="sr-only">Loading activity</span>
        <Skeleton className="h-5 w-72" />
        <Skeleton className="h-5 w-56" />
        <Skeleton className="h-5 w-64" />
      </div>
    );
  }

  return (
    <>
      <ol aria-label="Activity" className="divide-y rounded-lg border bg-card">
        {data.pages
          .flatMap((page) => page.items)
          .map((entry) => (
            <li key={entry.id} className="flex gap-3 px-4 py-3 text-sm">
              <ActorAvatar actor={entry.actor} />
              <div className="min-w-0 flex-1 space-y-1">
                <p className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                  <span>
                    <span className="font-medium">{actorName(entry.actor)}</span> {headlineOf(entry)}
                  </span>
                  <Timestamp value={entry.occurredAt} className="text-muted-foreground" />
                  {entry.isInternal && <InternalLabel>Internal</InternalLabel>}
                </p>
                {entry.changes.map((change) => (
                  <ChangeLine key={change.field} change={change} />
                ))}
              </div>
            </li>
          ))}
      </ol>
      {hasNextPage && (
        <div className="mt-4 text-center">
          <Button
            variant="outline"
            size="sm"
            disabled={isFetchingNextPage}
            onClick={() => void fetchNextPage()}
          >
            {isFetchingNextPage ? 'Loading…' : 'Show earlier activity'}
          </Button>
        </div>
      )}
    </>
  );
}

function ChangeLine({ change: { field, from, to } }: { change: Change }) {
  const label = fieldLabels[field] ?? field;

  if (field === 'description') {
    return (
      <details className="text-muted-foreground">
        <summary className="w-fit cursor-pointer">Description before the change</summary>
        <p className="mt-1 border-l-2 pl-3 break-words whitespace-pre-wrap">{from}</p>
      </details>
    );
  }

  return (
    <p className="break-words text-muted-foreground">
      {label}: {from !== null && <s>{displayValue(field, from)}</s>} {from !== null && to !== null && '→ '}
      {to === null ? 'removed' : <span className="text-foreground">{displayValue(field, to)}</span>}
    </p>
  );
}
