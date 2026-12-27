import { useSelector } from '@tanstack/react-form';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { type ReactNode, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { focusTable } from '@/components/data-table/focus-table';
import type { RowSelection } from '@/components/data-table/use-row-selection';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import type { BulkChange, BulkTarget } from '../api/tickets.api';
import { statusLabels } from '../labels';
import type { TicketCriteria } from '../list-search';
import { bulkChangeOptions } from '../mutations/ticket.mutations';
import { ticketQueries } from '../queries/ticket.options';
import type { BulkResult, TicketListItem, TicketPriority, TicketStatus } from '../schemas/ticket.schemas';
import { useIdempotencyKey } from '../use-idempotency-key';
import { PlacementFields } from './placement-fields';

/** What the server changes in one request. */
const MAX_TICKETS = 500;

export type BulkIntent =
  | { kind: 'status'; status: TicketStatus }
  | { kind: 'priority'; priority: TicketPriority }
  | { kind: 'placement' };

interface BulkDialogProps {
  tableId: string;
  intent: BulkIntent;
  selection: RowSelection<TicketListItem>;
  criteria: TicketCriteria;
  /** With true when a change was made, or at least tried. */
  onClose: (isDone: boolean) => void;
}

/** Says how many tickets a change will reach, makes it, and says what became of each. */
export function BulkDialog({ tableId, intent, selection, criteria, onClose }: BulkDialogProps) {
  // Kept from when the dialog opened: neither the tickets nor their versions may change behind it.
  const [target] = useState(() => ({
    isAll: selection.isAll,
    tickets: selection.rows,
    body: (selection.isAll
      ? { filter: criteria }
      : { tickets: selection.rows.map(({ id, version }) => ({ id, version })) }) satisfies BulkTarget,
  }));
  const bulk = useMutation(bulkChangeOptions(useQueryClient()));
  const idempotency = useIdempotencyKey();
  // The list behind the dialog may be a while old, so what matches is counted again.
  const matching = useQuery({ ...ticketQueries.count(criteria), enabled: target.isAll && !bulk.data });
  const count = target.isAll ? matching.data : target.tickets.length;
  const isTooMany = count !== undefined && count > MAX_TICKETS;

  const apply = (change: BulkChange) => {
    const body = { ...target.body, ...change };
    return bulk.mutateAsync({ body, key: idempotency.keyFor(body) });
  };

  return (
    <Dialog
      open
      onOpenChange={() => {
        // Closing it now would hide what becomes of the tickets.
        if (!bulk.isPending) onClose(!bulk.isIdle);
      }}
    >
      <DialogContent
        onCloseAutoFocus={(event) => {
          if (bulk.isIdle) return;
          // The button that opened this goes away with the selection.
          event.preventDefault();
          focusTable(tableId);
        }}
      >
        {bulk.data ? (
          <Outcome
            result={bulk.data}
            onClose={() => {
              onClose(true);
            }}
          />
        ) : (
          <>
            <DialogTitle>{titleOf(intent)}</DialogTitle>
            <DialogDescription>
              {count === undefined
                ? 'Counting the tickets…'
                : `${ticketsOf(count)} ${target.isAll ? (count === 1 ? 'matches' : 'match') : 'selected'}.`}
              {target.isAll &&
                !isTooMany &&
                ' The change applies to every ticket that matches the filters at the moment you confirm.'}
            </DialogDescription>
            <div className="mt-4 space-y-4">
              {isTooMany && (
                <p className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning">
                  At most {MAX_TICKETS} tickets can be changed at once. Change them in parts, for example with
                  a filter.
                </p>
              )}
              <FormError error={bulk.error ?? matching.error} />
              {intent.kind === 'placement' ? (
                <PlacementForm
                  tickets={target.tickets}
                  isBlocked={count === undefined || count === 0 || isTooMany}
                  onCancel={() => {
                    onClose(!bulk.isIdle);
                  }}
                  onSubmit={apply}
                />
              ) : (
                <DialogFooter>
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={bulk.isPending}
                    onClick={() => {
                      onClose(!bulk.isIdle);
                    }}
                  >
                    Cancel
                  </Button>
                  <Button
                    size="sm"
                    disabled={bulk.isPending || count === undefined || count === 0 || isTooMany}
                    onClick={() => {
                      // A failure is shown above from the state of the mutation.
                      apply(
                        intent.kind === 'status' ? { status: intent.status } : { priority: intent.priority },
                      ).catch(() => undefined);
                    }}
                  >
                    {bulk.isPending ? 'Changing…' : 'Change'}
                  </Button>
                </DialogFooter>
              )}
            </div>
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}

function PlacementForm({
  tickets,
  isBlocked,
  onCancel,
  onSubmit,
}: {
  tickets: readonly TicketListItem[];
  isBlocked: boolean;
  onCancel: () => void;
  onSubmit: (change: BulkChange) => Promise<unknown>;
}) {
  const [first] = tickets;
  const isSameDepartment = tickets.every(({ department }) => department.id === first?.department.id);
  const [initial] = useState({
    departmentId: first && isSameDepartment ? first.department.id : '',
    teamId: '',
    assigneeId: '',
  });
  const { data: departments = [] } = useQuery(directoryQueries.departments());

  const form = useAppForm({
    defaultValues: initial,
    validators: {
      onSubmit: ({ value }) =>
        value.departmentId === '' ? { fields: { departmentId: 'Choose a department.' } } : undefined,
    },
    onSubmit: async ({ value, formApi }) => {
      try {
        await onSubmit({
          placement: {
            departmentId: value.departmentId,
            teamId: value.teamId || null,
            assigneeId: value.assigneeId || null,
          },
        });
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });
  const departmentId = useSelector(form.store, (state) => state.values.departmentId);
  const department = departments.find(({ id }) => id === departmentId);
  // Of tickets on other pages nothing is known when everything is selected.
  const mayMove = first === undefined || tickets.some((ticket) => ticket.department.id !== departmentId);

  return (
    <Form className="space-y-4" onSubmit={() => form.handleSubmit()}>
      <PlacementFields form={form} departmentPlaceholder="Choose a department">
        {department && mayMove && (
          <p className="rounded-md bg-tone-info-surface p-3 text-sm text-tone-info">
            {department.name} takes over tickets that belong to another department, with their internal notes.
            Their category is cleared.
            {!department.worksHere && ' You will no longer be able to work on them.'}
          </p>
        )}
      </PlacementFields>
      <p className="text-sm text-muted-foreground">
        Every ticket gets this team and assignee, whatever it has now.
      </p>
      <DialogFooter>
        <Button type="button" variant="outline" size="sm" onClick={onCancel}>
          Cancel
        </Button>
        {isBlocked ? (
          <Button type="button" size="sm" disabled>
            Assign
          </Button>
        ) : (
          <form.AppForm>
            <form.SubmitButton label="Assign" pendingLabel="Assigning…" size="sm" />
          </form.AppForm>
        )}
      </DialogFooter>
    </Form>
  );
}

function Outcome({ result, onClose }: { result: BulkResult; onClose: () => void }) {
  const heading = useRef<HTMLHeadingElement>(null);
  const { changed, unchanged, failures } = result;

  useEffect(() => {
    // The button that was pressed is gone.
    heading.current?.focus();
  }, []);

  return (
    <>
      <DialogTitle ref={heading} tabIndex={-1} className="outline-none">
        {changed === 0 ? 'No ticket changed' : `${ticketsOf(changed)} changed`}
      </DialogTitle>
      <DialogDescription>
        {[
          unchanged > 0 &&
            `${ticketsOf(unchanged)} already ${unchanged === 1 ? 'was' : 'were'} as you asked.`,
          failures.length > 0 && `${ticketsOf(failures.length)} could not be changed:`,
          unchanged === 0 && failures.length === 0 && 'Everything went well.',
        ]
          .filter(Boolean)
          .join(' ')}
      </DialogDescription>
      {failures.length > 0 && (
        <ul className="mt-4 max-h-72 divide-y overflow-y-auto rounded-md border text-sm">
          {failures.map(({ id, number, subject, reason }) => (
            <li key={id} className="px-3 py-2">
              {number === null ? (
                <span className="font-medium">A ticket that you cannot open</span>
              ) : (
                <Link
                  to={`/tickets/${id}`}
                  className="rounded-sm font-medium underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
                >
                  <span className="font-mono">{number}</span> {subject}
                </Link>
              )}
              <Reason>{reason}</Reason>
            </li>
          ))}
        </ul>
      )}
      <DialogFooter>
        <Button size="sm" onClick={onClose}>
          Close
        </Button>
      </DialogFooter>
    </>
  );
}

function Reason({ children }: { children: ReactNode }) {
  return <span className="block text-muted-foreground">{children}</span>;
}

function titleOf(intent: BulkIntent) {
  if (intent.kind === 'status') return `Change the status to “${statusLabels[intent.status].label}”?`;
  if (intent.kind === 'priority') return `Change the priority to ${intent.priority}?`;
  return 'Assign tickets';
}

function ticketsOf(count: number) {
  return `${count.toLocaleString('en-GB')} ${count === 1 ? 'ticket' : 'tickets'}`;
}
