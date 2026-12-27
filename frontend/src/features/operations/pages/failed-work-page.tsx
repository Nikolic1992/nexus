import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { RotateCwIcon } from 'lucide-react';
import { Link } from 'react-router';
import { dataTableColumns } from '@/components/data-table/features';
import { FormError } from '@/components/form/form-error';
import { ManagedPage } from '@/components/managed/managed-page';
import { useManagedList } from '@/components/managed/use-managed-list';
import { Timestamp } from '@/components/timestamp';
import { Button } from '@/components/ui/button';
import { retryWorkOptions } from '../mutations/operations.mutations';
import { operationsQueries } from '../queries/operations.options';
import type { FailedWork } from '../schemas/operations.schemas';

const helper = dataTableColumns<FailedWork>();

const queues: Record<string, string> = {
  AutomationEvent: 'Workflow rule or escalation',
  OutboxMessage: 'Audit log and notifications',
};

/** "ticket.comment_added" and "SlaBreached" become "comment added" and "sla breached". */
function eventName({ type }: FailedWork): string {
  const words = type
    .replace(/^ticket\./, '')
    .replaceAll('_', ' ')
    .replaceAll(/([a-z])([A-Z])/g, '$1 $2')
    .toLowerCase();
  return words.replace(/^sla\b/, 'SLA');
}

const columns = helper.columns([
  helper.accessor('type', {
    header: 'Work',
    meta: { label: 'Work' },
    cell: ({ row: { original: work }, table }) => {
      const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

      return (
        <>
          <span className="block font-medium">{queues[work.queue] ?? work.queue}</span>
          <span className="block text-xs text-muted-foreground">
            After: {eventName(work)}, <Timestamp value={work.occurredAt} />
          </span>
          {isHere('ticket') && <TicketOf work={work} />}
          {isHere('lastError') && <span className="block font-mono text-xs">{work.lastError}</span>}
          {isHere('retry') && (
            <span className="mt-2 block">
              <RetryButton work={work} />
            </span>
          )}
        </>
      );
    },
  }),
  helper.display({
    id: 'ticket',
    header: 'Ticket',
    meta: { label: 'Ticket', from: 672 },
    size: 240,
    cell: ({ row: { original } }) => <TicketOf work={original} />,
  }),
  helper.accessor('lastError', {
    header: 'Last error',
    meta: { label: 'Last error', from: 900 },
    size: 230,
    cell: ({ getValue }) => (
      <span className="block truncate font-mono text-xs" title={getValue() ?? undefined}>
        {getValue() ?? '–'}
      </span>
    ),
  }),
  helper.accessor('failedAt', {
    header: 'Given up',
    meta: { label: 'Given up', from: 800 },
    size: 140,
    cell: ({ getValue }) => <Timestamp value={getValue()} className="text-muted-foreground" />,
  }),
  helper.display({
    id: 'retry',
    header: () => <span className="sr-only">Try again</span>,
    meta: { label: 'Try again', from: 672, align: 'end' },
    size: 120,
    cell: ({ row: { original } }) => <RetryButton work={original} />,
  }),
]);

function TicketOf({ work: { ticket } }: { work: FailedWork }) {
  if (!ticket) return <span className="text-muted-foreground">Not available</span>;

  return (
    <Link
      to={`/tickets/${ticket.id}`}
      className="block truncate rounded-sm text-primary underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
    >
      {ticket.number} {ticket.subject}
    </Link>
  );
}

function RetryButton({ work }: { work: FailedWork }) {
  const retry = useMutation(retryWorkOptions(useQueryClient()));

  return (
    <>
      <Button
        variant="outline"
        size="xs"
        disabled={retry.isPending}
        aria-label={`Try again: ${queues[work.queue] ?? work.queue}, ${eventName(work)}${work.ticket ? `, ${work.ticket.number}` : ''}`}
        onClick={() => {
          retry.mutate([work.id]);
        }}
      >
        <RotateCwIcon aria-hidden />
        Try again
      </Button>
      {retry.error && (
        <span role="alert" className="block text-xs text-tone-danger">
          That did not work.
        </span>
      )}
    </>
  );
}

export function FailedWorkPage() {
  const [list, changeList] = useManagedList([]);
  const query = useQuery(operationsQueries.failedWork(list.page, list.pageSize));
  const retry = useMutation(retryWorkOptions(useQueryClient()));
  const shown = query.data?.items ?? [];

  return (
    <ManagedPage
      title="Failed work"
      description="NEXUS does some things after a change: it applies rules, escalates, notifies people and writes the audit log. What failed eight times waits here until somebody has it tried again."
      actions={
        shown.length > 1 && (
          <Button
            variant="outline"
            size="sm"
            disabled={retry.isPending}
            onClick={() => {
              retry.mutate(shown.map(({ id }) => id));
            }}
          >
            <RotateCwIcon aria-hidden />
            {retry.isPending ? 'Trying…' : `Try all ${shown.length} on this page again`}
          </Button>
        )
      }
      toolbar={
        <div className="w-full">
          <FormError error={retry.error} />
          <p role="status" className="text-sm text-tone-success">
            {retry.data &&
              `${retry.data.retried === 1 ? 'One is' : `${retry.data.retried} are`} being tried again. What fails once more comes back here.`}
          </p>
        </div>
      }
      tableId="failed-work"
      columns={columns}
      query={query}
      list={list}
      onListChange={changeList}
      emptyTitle="Nothing has failed"
      emptyText="Everything that NEXUS had to do after a change has been done, or is still being tried."
    />
  );
}
