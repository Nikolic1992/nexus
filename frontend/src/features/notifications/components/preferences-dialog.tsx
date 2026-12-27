import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ErrorState } from '@/components/error-state';
import { useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { EditorFooter } from '@/components/managed/editor-footer';
import { Checkbox } from '@/components/ui/checkbox';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { Skeleton } from '@/components/ui/skeleton';
import { savePreferencesOptions } from '../mutations/notification.mutations';
import { preferenceLabels } from '../notification-text';
import { notificationQueries } from '../queries/notification.options';
import type { NotificationPreference } from '../schemas/notification.schemas';

export function PreferencesDialog({ onClose }: { onClose: () => void }) {
  const { data, error, isFetching, refetch } = useQuery(notificationQueries.preferences());

  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-lg">
        <DialogTitle>Notification settings</DialogTitle>
        <DialogDescription>
          Choose what NEXUS tells you about, here in the app. You never hear about what you did yourself.
        </DialogDescription>
        {data ? (
          <PreferencesForm preferences={data} onClose={onClose} />
        ) : error ? (
          <div className="mt-5">
            <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
          </div>
        ) : (
          <div role="status" className="mt-5 space-y-3">
            <span className="sr-only">Loading settings</span>
            <Skeleton className="h-9 w-full" />
            <Skeleton className="h-9 w-full" />
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}

function PreferencesForm({
  preferences,
  onClose,
}: {
  preferences: readonly NotificationPreference[];
  onClose: () => void;
}) {
  const save = useMutation(savePreferencesOptions(useQueryClient()));
  const form = useAppForm({
    defaultValues: { disabled: preferences.filter(({ isEnabled }) => !isEnabled).map(({ kind }) => kind) },
    onSubmit: async ({ value }) => {
      // A failure is shown above the choices, which stay as they are.
      await save.mutateAsync(value.disabled).then(onClose, () => undefined);
    },
  });

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => form.handleSubmit()}>
      <FormError error={save.error} />
      <form.Field name="disabled">
        {(field) => (
          <fieldset className="space-y-1">
            <legend className="mb-1.5 text-sm font-medium">Tell me when</legend>
            {preferences.map(({ kind }) => (
              <label key={kind} className="flex cursor-pointer items-start gap-2.5 py-1.5 text-sm">
                <Checkbox
                  className="mt-0.5"
                  checked={!field.state.value.includes(kind)}
                  onChange={(event) => {
                    const others = field.state.value.filter((other) => other !== kind);
                    field.handleChange(event.target.checked ? others : [...others, kind]);
                  }}
                />
                <span>
                  {preferenceLabels[kind]?.label ?? kind}
                  <span className="block text-muted-foreground">{preferenceLabels[kind]?.description}</span>
                </span>
              </label>
            ))}
          </fieldset>
        )}
      </form.Field>
      <EditorFooter onCancel={onClose}>
        <form.AppForm>
          <form.SubmitButton label="Save settings" pendingLabel="Saving…" size="sm" />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}
