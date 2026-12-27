import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Avatar } from '@/components/avatar';
import { Timestamp } from '@/components/timestamp';
import { Button } from '@/components/ui/button';
import { useCurrentUser } from '@/features/auth/current-user';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { formatDateTime } from '@/lib/format';
import { assignTicketOptions } from '../mutations/ticket.mutations';
import type { TicketDetail } from '../schemas/ticket.schemas';
import { ActionError } from './action-error';
import { DueDate, PriorityMark } from './ticket-badges';

export function TicketDetails({ ticket }: { ticket: TicketDetail }) {
  return (
    <section aria-labelledby="details-heading" className="px-4 py-4">
      <h2 id="details-heading" className="sr-only">
        Details
      </h2>
      <dl className="grid grid-cols-[6.5rem_minmax(0,1fr)] gap-x-3 gap-y-3 text-sm">
        <Row label="Requester">
          <span className="block">{ticket.requester.displayName}</span>
          <a
            href={`mailto:${ticket.requester.email}`}
            className="block truncate rounded-sm text-muted-foreground underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
          >
            {ticket.requester.email}
          </a>
        </Row>
        <Row label="Assignee">
          <Assignee ticket={ticket} />
        </Row>
        <Row label="Department">
          {ticket.department.name}
          {ticket.team && <span className="block text-muted-foreground">{ticket.team.name}</span>}
        </Row>
        <Row label="Priority">
          <PriorityMark priority={ticket.priority} />
        </Row>
        <Row label="Category">{ticket.category?.name ?? <Nothing />}</Row>
        <Row label="Due">
          <DueDate dueAt={ticket.dueAt} status={ticket.status} />
          {ticket.dueAt && (
            <span className="block text-muted-foreground tabular-nums">{formatDateTime(ticket.dueAt)}</span>
          )}
        </Row>
        <Row label="Tags">
          {ticket.tags.length === 0 ? (
            <Nothing />
          ) : (
            <ul className="flex flex-wrap gap-1">
              {ticket.tags.map((tag) => (
                <li key={tag} className="rounded-sm bg-secondary px-1.5 text-secondary-foreground">
                  {tag}
                </li>
              ))}
            </ul>
          )}
        </Row>
        <Row label="Opened">
          <Timestamp value={ticket.createdAt} />
        </Row>
        <Row label="Updated">
          <Timestamp value={ticket.updatedAt} />
        </Row>
        {ticket.resolvedAt && (
          <Row label="Resolved">
            <Timestamp value={ticket.resolvedAt} />
          </Row>
        )}
        {ticket.closedAt && (
          <Row label="Closed">
            <Timestamp value={ticket.closedAt} />
          </Row>
        )}
      </dl>
    </section>
  );
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </>
  );
}

function Nothing() {
  return <span className="text-muted-foreground">None</span>;
}

/** Taking a ticket is the most frequent assignment, so it needs one click and no dialog. */
function Assignee({ ticket }: { ticket: TicketDetail }) {
  const user = useCurrentUser();
  const assign = useMutation(assignTicketOptions(useQueryClient(), ticket.id));
  const { data: people = [] } = useQuery({
    ...directoryQueries.assignees({ departmentId: ticket.department.id, teamId: ticket.team?.id }),
    enabled: ticket.abilities.assign,
  });
  const mayTake =
    ticket.abilities.assign && ticket.assignee?.id !== user.id && people.some(({ id }) => id === user.id);

  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5">
      {ticket.assignee ? (
        <span className="flex items-center gap-2">
          <Avatar name={ticket.assignee.displayName} className="size-5 text-[0.625rem]" />
          {ticket.assignee.displayName}
        </span>
      ) : (
        <span className="text-muted-foreground">Nobody yet</span>
      )}
      {mayTake && (
        <Button
          variant="outline"
          size="xs"
          disabled={assign.isPending}
          onClick={() => {
            assign.mutate({
              version: ticket.version,
              departmentId: ticket.department.id,
              teamId: ticket.team?.id ?? null,
              assigneeId: user.id,
            });
          }}
        >
          {assign.isPending ? 'Assigning…' : 'Assign to me'}
        </Button>
      )}
      <ActionError error={assign.error} />
    </div>
  );
}
