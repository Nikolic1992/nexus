import { useSelector } from '@tanstack/react-form';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { ErrorState } from '@/components/error-state';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Page } from '@/components/layout/page';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { Skeleton } from '@/components/ui/skeleton';
import { counted } from '../labels';
import { saveSettingsOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import type { OrganizationSettings } from '../schemas/administration.schemas';

export function SettingsPage() {
  const { data, error, isFetching, refetch } = useQuery(administrationQueries.settings());

  return (
    <Page title="Settings" description="What applies to the whole organisation.">
      {data ? (
        <SettingsForm settings={data} />
      ) : error ? (
        <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
      ) : (
        <div role="status" className="space-y-3">
          <span className="sr-only">Loading settings</span>
          <Skeleton className="h-5 w-32" />
          <Skeleton className="h-9 w-80" />
        </div>
      )}
    </Page>
  );
}

function SettingsForm({ settings }: { settings: OrganizationSettings }) {
  const queryClient = useQueryClient();
  const [isSaved, setIsSaved] = useState(false);
  const {
    submit,
    error,
    base = settings,
    theirs,
    dismissTheirs,
  } = useVersionedSave({
    item: settings,
    options: saveSettingsOptions(queryClient),
    load: () => queryClient.query({ ...administrationQueries.settings(), staleTime: 0 }),
  });
  const form = useAppForm({
    defaultValues: { timeZone: settings.timeZone },
    listeners: {
      onChange: () => {
        setIsSaved(false);
      },
    },
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(value)) setIsSaved(true);
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const timeZone = useSelector(form.store, (state) => state.values.timeZone);
  const isChanged = timeZone !== base.timeZone;

  return (
    <Form className="max-w-md space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset({ timeZone: theirs.timeZone }, { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <form.AppField name="timeZone">
        {(field) => (
          <field.SelectField
            label="Time zone"
            description="Business hours, holidays and the days in reports follow it."
            options={timeZones(settings.timeZone).map((name) => ({
              value: name,
              label: name.replaceAll('_', ' '),
            }))}
          />
        )}
      </form.AppField>
      {isChanged && settings.openTickets > 0 && (
        <p role="status" className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning">
          The SLA deadlines of {counted(settings.openTickets, 'open ticket')} are worked out again. Some may
          turn out to be missed.
        </p>
      )}
      <div className="flex items-center gap-3">
        <form.AppForm>
          <form.SubmitButton
            label={theirs ? 'Replace their version' : 'Save settings'}
            pendingLabel="Saving…"
            size="sm"
            disabled={!isChanged}
          />
        </form.AppForm>
        <p role="status" className="text-sm text-tone-success">
          {isSaved && 'Settings saved'}
        </p>
      </div>
    </Form>
  );
}

/** Every zone that this browser knows, and the one that is set, which it may not know. */
function timeZones(current: string): string[] {
  return [...new Set([current, 'UTC', ...Intl.supportedValuesOf('timeZone')])].toSorted((a, b) =>
    a.localeCompare(b),
  );
}
