import { useSelector } from '@tanstack/react-form';
import { useQueryClient } from '@tanstack/react-query';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { LabelledCheckbox } from '@/components/form/labelled-checkbox';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { useCurrentUser } from '@/features/auth/current-user';
import { permissionLabel, roleLabel } from '@/features/auth/labels';
import { counted, reachLabels } from '../labels';
import { saveRoleOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import type { Role } from '../schemas/administration.schemas';

interface RoleDialogProps {
  role: Role;
  onClose: () => void;
}

export function RoleDialog({ role, onClose }: RoleDialogProps) {
  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-2xl">
        <DialogTitle>{roleLabel(role.name)}</DialogTitle>
        <DialogDescription>
          Sees: {reachLabels[role.reach].toLowerCase()}. A change applies to{' '}
          {role.people === 1 ? 'the one person' : `all ${role.people.toLocaleString('en-GB')} people`} with
          this role from their next click on.
        </DialogDescription>
        <RoleForm role={role} onClose={onClose} />
      </DialogContent>
    </Dialog>
  );
}

function RoleForm({ role, onClose }: RoleDialogProps) {
  const queryClient = useQueryClient();
  const { permissions: mine } = useCurrentUser();
  const { submit, error, base, theirs, dismissTheirs } = useVersionedSave({
    item: role,
    options: saveRoleOptions(queryClient),
    load: async (name) => {
      const roles = await queryClient.query({ ...administrationQueries.roles(), staleTime: 0 });
      const latest = roles.find((other) => other.name === name);
      if (!latest) throw new Error(`The role ${name} is gone.`);
      return latest;
    },
  });
  const form = useAppForm({
    defaultValues: { permissions: role.permissions },
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(value)) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const permissions = useSelector(form.store, (state) => state.values.permissions);
  const before = (base ?? role).permissions;
  const isChanged =
    before.length !== permissions.length || before.some((name) => !permissions.includes(name));
  const losesTickets = before.includes('tickets.read') && !permissions.includes('tickets.read');

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset({ permissions: theirs.permissions }, { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <form.Field name="permissions">
        {(field) => (
          <fieldset>
            <legend className="mb-1 text-sm font-medium">Permissions</legend>
            <div className="grid gap-x-6 sm:grid-cols-2">
              {role.allowed.map((permission) => (
                <LabelledCheckbox
                  key={permission}
                  checked={field.state.value.includes(permission)}
                  disabled={!mine.includes(permission)}
                  onChange={(isChecked) => {
                    const others = field.state.value.filter((other) => other !== permission);
                    field.handleChange(isChecked ? [...others, permission] : others);
                  }}
                >
                  {permissionLabel(permission)}
                </LabelledCheckbox>
              ))}
            </div>
          </fieldset>
        )}
      </form.Field>
      <p className="text-sm text-muted-foreground">
        {role.reach === 'Organization'
          ? 'You can only give permissions that you have yourself.'
          : 'Permissions that concern the whole organisation are not offered, because this role does not see it.'}
      </p>
      {losesTickets && (
        <p role="status" className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning">
          Without “{permissionLabel('tickets.read')}”, {counted(role.people, 'person', 'people')} will not see
          any ticket, their own included.
        </p>
      )}
      <EditorFooter onCancel={onClose}>
        <form.AppForm>
          <form.SubmitButton
            label={theirs ? 'Replace their version' : 'Save changes'}
            pendingLabel="Saving…"
            size="sm"
            disabled={!isChanged}
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}
