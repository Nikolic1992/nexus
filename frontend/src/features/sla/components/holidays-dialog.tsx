import { useIsMutating, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { parseISO } from 'date-fns';
import { XIcon } from 'lucide-react';
import { useState } from 'react';
import { DataTable } from '@/components/data-table/data-table';
import { dataTableColumns } from '@/components/data-table/features';
import { useDataTable } from '@/components/data-table/use-data-table';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { formatDays } from '@/lib/format';
import { addHolidayOptions, holidaysChangeKey, removeHolidayOptions } from '../mutations/sla.mutations';
import { slaQueries } from '../queries/sla.options';
import { holidayFormSchema, NAME_MAX_LENGTH } from '../schemas/sla-form.schemas';
import type { BusinessHours, Holiday } from '../schemas/sla.schemas';

interface HolidaysDialogProps {
  hours: BusinessHours;
  onClose: () => void;
}

const helper = dataTableColumns<Holiday>();

const columnsFor = (hoursId: string, onRemove: (holiday: Holiday) => void) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Holiday',
      meta: { label: 'Holiday' },
      cell: ({ row: { original }, table }) => (
        <>
          <span className="block truncate font-medium">{original.name}</span>
          {table.options.meta?.crowdedOut.has('date') && (
            <span className="text-xs text-muted-foreground">{dayOf(original)}</span>
          )}
        </>
      ),
    }),
    helper.accessor('date', {
      header: 'Day',
      meta: { label: 'Day', from: 480 },
      size: 190,
      cell: ({ row: { original } }) => <span className="tabular-nums">{dayOf(original)}</span>,
    }),
    helper.display({
      id: 'remove',
      header: () => <span className="sr-only">Remove</span>,
      meta: { label: 'Remove', align: 'end' },
      size: 72,
      cell: ({ row: { original } }) => (
        <RemoveButton hoursId={hoursId} holiday={original} onRemove={onRemove} />
      ),
    }),
  ]);

function RemoveButton({
  hoursId,
  holiday,
  onRemove,
}: {
  hoursId: string;
  holiday: Holiday;
  onRemove: (holiday: Holiday) => void;
}) {
  // Each removal is based on the version that the one before it left behind.
  const isBusy = useIsMutating({ mutationKey: holidaysChangeKey(hoursId) }) > 0;

  return (
    <Button
      variant="ghost"
      size="icon-sm"
      aria-label={`Remove ${holiday.name}, ${dayOf(holiday)}`}
      className="text-muted-foreground"
      disabled={isBusy}
      onClick={() => {
        onRemove(holiday);
      }}
    >
      <XIcon aria-hidden />
    </Button>
  );
}

/** Holidays belong to one set of business hours. Each change is saved at once. */
export function HolidaysDialog({ hours: opened, onClose }: HolidaysDialogProps) {
  const queryClient = useQueryClient();
  const query = useQuery({
    ...slaQueries.businessHours(opened.id),
    placeholderData: opened,
  });
  const hours = query.data ?? opened;
  const remove = useMutation(removeHolidayOptions(queryClient, opened.id));

  // Made once, like those of the pages. The version is looked up when a holiday is removed.
  const [columns] = useState(() =>
    columnsFor(opened.id, (holiday) => {
      const current = queryClient.getQueryData(slaQueries.businessHours(opened.id).queryKey) ?? opened;
      remove.mutate({ holidayId: holiday.id, version: current.version });
    }),
  );
  const model = useDataTable({
    id: 'holidays',
    getRowId,
    rows: hours.holidays,
    columns,
    compactBelow: 0,
  });

  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-2xl">
        <DialogTitle>Holidays of “{hours.name}”</DialogTitle>
        <DialogDescription>
          No work begins on these days. A night shift that began the evening before still ends as usual.
        </DialogDescription>
        <AddHoliday hours={hours} />
        <div className="mt-4 space-y-3">
          <FormError error={remove.error} />
          <DataTable
            model={model}
            label={`Holidays of ${hours.name}`}
            query={query}
            loadingLabel="Loading holidays"
            empty={<p className="text-muted-foreground">No holidays yet.</p>}
          />
        </div>
      </DialogContent>
    </Dialog>
  );
}

function AddHoliday({ hours }: { hours: BusinessHours }) {
  const add = useMutation(addHolidayOptions(useQueryClient(), hours.id));
  const form = useAppForm({
    defaultValues: { date: '', name: '' },
    validators: { onSubmit: holidayFormSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        await add.mutateAsync({ date: value.date, name: value.name.trim(), version: hours.version });
        formApi.reset();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });

  return (
    <Form className="mt-5 space-y-3" onSubmit={() => form.handleSubmit()}>
      <FormError error={add.error} />
      <div className="grid items-start gap-3 sm:grid-cols-[11rem_1fr_auto]">
        <form.AppField name="date">{(field) => <field.TextField label="Day" type="date" />}</form.AppField>
        <form.AppField name="name">
          {(field) => <field.TextField label="Name" maxLength={NAME_MAX_LENGTH} autoComplete="off" />}
        </form.AppField>
        <form.AppForm>
          <form.SubmitButton label="Add holiday" pendingLabel="Adding…" className="sm:mt-6.5" />
        </form.AppForm>
      </div>
    </Form>
  );
}

function getRowId({ id }: Holiday) {
  return id;
}

/** "Fri, 1 Jan 2027" */
function dayOf({ date }: Holiday): string {
  return `${parseISO(date).toLocaleDateString('en-GB', { weekday: 'short' })}, ${formatDays(date)}`;
}
