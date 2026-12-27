import { useSelector } from '@tanstack/react-form';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { LabelledCheckbox } from '@/components/form/labelled-checkbox';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { roleLabel } from '@/features/auth/labels';
import { counted, reachLabels } from '../labels';
import { saveUserOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import { type ManagedUser, roleNames } from '../schemas/administration.schemas';
import { Blocked, Consequences } from './consequences';
import { OpenTicketsLink } from './tickets-link';

interface UserDialogProps {
  user: ManagedUser;
  onClose: () => void;
}

export function UserDialog({ user, onClose }: UserDialogProps) {
  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-xl">
        <DialogTitle>{user.displayName}</DialogTitle>
        <DialogDescription>{user.email}</DialogDescription>
        <UserForm user={user} onClose={onClose} />
      </DialogContent>
    </Dialog>
  );
}

/** Everybody has one role. If somebody came to have several, the one with the most access is shown. */
function toForm({ roles, isActive }: ManagedUser) {
  return { role: roleNames.find((name) => roles.includes(name)) ?? 'Requester', isActive };
}

function UserForm({ user, onClose }: UserDialogProps) {
  const queryClient = useQueryClient();
  const { submit, error, base, theirs, dismissTheirs } = useVersionedSave({
    item: user,
    options: saveUserOptions(queryClient),
    load: (id) => queryClient.query({ ...administrationQueries.user(id), staleTime: 0 }),
  });
  const form = useAppForm({
    defaultValues: toForm(user),
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(value)) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const { data: roles = [] } = useQuery(administrationQueries.roles());
  const { role, isActive } = useSelector(form.store, (state) => state.values);

  const now = toForm(base ?? user);
  const isLeaving = now.isActive && !isActive;
  // From work on tickets to only asking for something.
  const stopsWorking = now.role !== 'Requester' && role === 'Requester';
  const losesTickets = isLeaving || (stopsWorking && isActive);
  const impact = useQuery({ ...administrationQueries.userImpact(user.id), enabled: losesTickets });
  // Only while the role they have counts, and their account does.
  const isLastSuperAdmin =
    impact.data?.isLastSuperAdmin === true && (isLeaving || (now.role === 'SuperAdmin' && role !== now.role));
  const chosen = roles.find(({ name }) => name === role);

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset(toForm(theirs), { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <form.AppField name="role">
        {(field) => (
          <field.SelectField
            label="Role"
            description={chosen && `Sees: ${reachLabels[chosen.reach].toLowerCase()}.`}
            options={roles
              .filter(({ name, mayGrant }) => mayGrant || name === now.role)
              .map(({ name }) => ({ value: name, label: roleLabel(name) }))}
          />
        )}
      </form.AppField>
      <form.Field name="isActive">
        {(field) => (
          <LabelledCheckbox
            checked={field.state.value}
            onChange={(isChecked) => {
              field.handleChange(isChecked);
            }}
            className="font-medium"
          >
            Account is active
          </LabelledCheckbox>
        )}
      </form.Field>
      {user.teams.length > 0 && (
        <p className="text-sm text-muted-foreground">
          Teams: {user.teams.map(({ name, department }) => `${name} (${department})`).join(', ')}
        </p>
      )}
      {losesTickets &&
        (isLastSuperAdmin ? (
          <Blocked>
            This is the last active super admin. Make somebody else one first, or nobody could change the
            permissions of roles any more.
          </Blocked>
        ) : (
          <Consequences
            title={
              isLeaving
                ? `${user.displayName} is signed out everywhere at once`
                : `${user.displayName} no longer works on tickets`
            }
            query={impact}
          >
            {({ openTickets, workflowRules, savedViews }) => [
              isLeaving && 'They cannot sign in again until their account is active.',
              stopsWorking && user.teams.length > 0 && 'They leave their teams.',
              openTickets > 0 && (
                <>
                  <OpenTicketsLink search={{ assignee: [user.id] }}>
                    {counted(openTickets, 'open ticket')}
                  </OpenTicketsLink>{' '}
                  {openTickets === 1 ? 'goes' : 'go'} back to the team without an assignee.
                </>
              ),
              openTickets === 0 && 'No open ticket is assigned to them.',
              workflowRules > 0 &&
                `${counted(workflowRules, 'workflow rule')} can no longer assign tickets to them. Change ${workflowRules === 1 ? 'it' : 'them'} afterwards.`,
              savedViews > 0 &&
                `${counted(savedViews, 'saved view')} ${savedViews === 1 ? 'filters' : 'filter'} by this person and will find less.`,
            ]}
          </Consequences>
        ))}
      <EditorFooter onCancel={onClose}>
        <form.AppForm>
          <form.SubmitButton
            label={theirs ? 'Replace their version' : isLeaving ? 'Deactivate account' : 'Save changes'}
            pendingLabel="Saving…"
            size="sm"
            variant={isLeaving ? 'destructive' : 'default'}
            disabled={losesTickets && (impact.data === undefined || impact.isFetching || isLastSuperAdmin)}
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}
