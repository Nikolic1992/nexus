import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSelector } from '@tanstack/react-form';
import { useState } from 'react';
import { useNavigate } from 'react-router';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { assignTicketOptions } from '../mutations/ticket.mutations';
import { withNotice } from '../notice';
import { ticketQueries } from '../queries/ticket.options';
import type { TicketDetail } from '../schemas/ticket.schemas';
import { ActionError } from './action-error';

interface AssignDialogProps {
  ticket: TicketDetail;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

export function AssignDialog({ ticket, open, onOpenChange }: AssignDialogProps) {
  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogTitle>Assign {ticket.number}</DialogTitle>
        <DialogDescription>
          Now with{' '}
          {[ticket.department.name, ticket.team?.name, ticket.assignee?.displayName ?? 'nobody']
            .filter(Boolean)
            .join(', ')}
          .
        </DialogDescription>
        <AssignForm
          ticket={ticket}
          onDone={() => {
            onOpenChange(false);
          }}
        />
      </DialogContent>
    </Dialog>
  );
}

function AssignForm({ ticket, onDone }: { ticket: TicketDetail; onDone: () => void }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const assign = useMutation(assignTicketOptions(queryClient, ticket.id));
  // Kept from when the dialog opened. A silent refresh behind it must not let this overwrite a change
  // that nobody has read; only a conflict that was shown moves it on.
  const [version, setVersion] = useState(ticket.version);
  const [initial] = useState({
    departmentId: ticket.department.id,
    teamId: ticket.team?.id ?? '',
    assigneeId: ticket.assignee?.id ?? '',
  });
  const { data: departments = [] } = useQuery(directoryQueries.departments());
  const { data: teams = [] } = useQuery(directoryQueries.teams());

  const form = useAppForm({
    defaultValues: initial,
    onSubmit: async ({ value, formApi }) => {
      try {
        const updated = await assign.mutateAsync({
          version,
          departmentId: value.departmentId,
          teamId: value.teamId || null,
          assigneeId: value.assigneeId || null,
        });
        onDone();
        if (!updated) {
          const department =
            departments.find(({ id }) => id === value.departmentId)?.name ?? 'another department';
          await navigate('/tickets', withNotice(`${ticket.number} now belongs to ${department}.`));
        }
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
        const latest = queryClient.getQueryData(ticketQueries.detail(ticket.id).queryKey);
        if (latest) setVersion(latest.version);
      }
    },
  });

  const departmentId = useSelector(form.store, (state) => state.values.departmentId);
  const teamId = useSelector(form.store, (state) => state.values.teamId);
  const people = useQuery(directoryQueries.assignees({ departmentId, teamId: teamId || undefined }));
  const leavesDepartment = departmentId !== ticket.department.id;
  const target = departments.find(({ id }) => id === departmentId);

  return (
    <Form className="mt-5 space-y-4" onSubmit={() => form.handleSubmit()}>
      <ActionError error={assign.error} />
      <form.AppField
        name="departmentId"
        listeners={{
          onChange: () => {
            form.setFieldValue('teamId', '');
            form.setFieldValue('assigneeId', '');
          },
        }}
      >
        {(field) => (
          <field.SelectField
            label="Department"
            options={departments.map(({ id, name }) => ({ value: id, label: name }))}
          />
        )}
      </form.AppField>
      {leavesDepartment && (
        <p className="rounded-md bg-tone-info-surface p-3 text-sm text-tone-info">
          {target?.name} takes over the ticket with its internal notes.
          {ticket.category && ' The category is cleared.'}
          {target && !target.worksHere && ' You will no longer be able to work on it.'}
        </p>
      )}
      <form.AppField
        name="teamId"
        listeners={{
          onChange: () => {
            form.setFieldValue('assigneeId', '');
          },
        }}
      >
        {(field) => (
          <field.SelectField
            label="Team"
            placeholder="No team"
            options={teams
              .filter((team) => team.departmentId === departmentId)
              .map(({ id, name }) => ({ value: id, label: name }))}
          />
        )}
      </form.AppField>
      <form.AppField name="assigneeId">
        {(field) => (
          <field.SelectField
            label="Assignee"
            placeholder={people.isPending ? 'Loading…' : 'Nobody'}
            disabled={people.isPending}
            description={people.isError ? 'The list of people could not be loaded.' : undefined}
            options={(people.data ?? []).map(({ id, displayName }) => ({ value: id, label: displayName }))}
          />
        )}
      </form.AppField>
      <DialogFooter>
        <Button type="button" variant="outline" size="sm" onClick={onDone}>
          Cancel
        </Button>
        <form.AppForm>
          <form.SubmitButton
            label={leavesDepartment ? 'Transfer' : 'Assign'}
            pendingLabel={leavesDepartment ? 'Transferring…' : 'Assigning…'}
            size="sm"
          />
        </form.AppForm>
      </DialogFooter>
    </Form>
  );
}
