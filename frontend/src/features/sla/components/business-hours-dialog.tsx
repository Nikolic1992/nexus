import { useQueryClient } from '@tanstack/react-query';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { deleteBusinessHoursOptions, saveBusinessHoursOptions } from '../mutations/sla.mutations';
import { slaQueries } from '../queries/sla.options';
import {
  businessHoursFormSchema,
  NAME_MAX_LENGTH,
  toBusinessHoursBody,
  toBusinessHoursForm,
} from '../schemas/sla-form.schemas';
import type { BusinessHours } from '../schemas/sla.schemas';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { GroupError } from '@/components/managed/group-error';
import { WeekEditor } from './week-editor';

interface BusinessHoursDialogProps {
  /** Undefined for new hours. */
  hours: BusinessHours | undefined;
  onClose: () => void;
}

export function BusinessHoursDialog({ hours, onClose }: BusinessHoursDialogProps) {
  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-2xl">
        <DialogTitle>{hours ? `Edit “${hours.name}”` : 'New business hours'}</DialogTitle>
        <DialogDescription>
          {hours ? `In the time zone ${hours.timeZone}. ` : 'In the time zone of the organisation. '}A period
          that ends before it begins ends on the next day.
        </DialogDescription>
        <BusinessHoursForm hours={hours} onClose={onClose} />
      </DialogContent>
    </Dialog>
  );
}

function BusinessHoursForm({ hours, onClose }: BusinessHoursDialogProps) {
  const queryClient = useQueryClient();
  const { submit, error, theirs, dismissTheirs } = useVersionedSave({
    item: hours,
    options: saveBusinessHoursOptions(queryClient),
    load: (id) => queryClient.query({ ...slaQueries.businessHours(id), staleTime: 0 }),
  });

  const form = useAppForm({
    defaultValues: toBusinessHoursForm(hours),
    validators: { onSubmit: businessHoursFormSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(toBusinessHoursBody(value))) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset(toBusinessHoursForm(theirs), { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <form.AppField name="name">
        {(field) => <field.TextField label="Name" maxLength={NAME_MAX_LENGTH} autoComplete="off" />}
      </form.AppField>
      <form.Field name="periods">
        {(field) => (
          <fieldset className="space-y-2">
            <legend className="mb-1.5 text-sm font-medium">Week</legend>
            <WeekEditor
              value={field.state.value}
              hasError={field.state.meta.errors.length > 0}
              onChange={field.handleChange}
            />
            <GroupError errors={field.state.meta.errors} />
          </fieldset>
        )}
      </form.Field>
      <EditorFooter
        onCancel={onClose}
        deletion={
          hours && {
            target: hours,
            options: deleteBusinessHoursOptions(queryClient),
            title: `Delete “${hours.name}”?`,
            consequence:
              hours.policyCount > 0
                ? 'A policy is measured in these hours, so they cannot be deleted until it has others.'
                : 'Their holidays are deleted as well.',
            confirmLabel: 'Delete hours',
            onDeleted: onClose,
          }
        }
      >
        <form.AppForm>
          <form.SubmitButton
            label={theirs ? 'Replace their version' : hours ? 'Save changes' : 'Create hours'}
            pendingLabel="Saving…"
            size="sm"
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}
