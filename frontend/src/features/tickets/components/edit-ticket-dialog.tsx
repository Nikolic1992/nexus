import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { ApiError } from '@/lib/api';
import { changesSince, type Overlap, rebase, toEditForm } from '../edit-form';
import { updateTicketOptions } from '../mutations/ticket.mutations';
import { ticketQueries } from '../queries/ticket.options';
import { editTicketFormSchema } from '../schemas/ticket-form.schemas';
import { type TicketDetail, ticketPriorities } from '../schemas/ticket.schemas';

interface EditTicketDialogProps {
  ticket: TicketDetail;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

export function EditTicketDialog({ ticket, open, onOpenChange }: EditTicketDialogProps) {
  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-2xl">
        <DialogTitle>Edit {ticket.number}</DialogTitle>
        <DialogDescription>Changes appear in the ticket’s activity.</DialogDescription>
        <EditForm
          opened={ticket}
          onDone={() => {
            onOpenChange(false);
          }}
        />
      </DialogContent>
    </Dialog>
  );
}

/** Works on the ticket as it was when the dialog opened, so a refresh cannot touch what is being typed. */
function EditForm({ opened, onDone }: { opened: TicketDetail; onDone: () => void }) {
  const queryClient = useQueryClient();
  const [initial] = useState(() => toEditForm(opened));
  const [base, setBase] = useState(opened);
  const [overlaps, setOverlaps] = useState<Overlap[]>();
  const update = useMutation(updateTicketOptions(queryClient, opened.id));
  const { data: categories = [] } = useQuery(directoryQueries.categories());
  const { data: tags = [] } = useQuery(directoryQueries.tags());

  const form = useAppForm({
    defaultValues: initial,
    validators: { onSubmit: editTicketFormSchema },
    onSubmit: async ({ value, formApi }) => {
      const changes = changesSince(base, editTicketFormSchema.parse(value));
      if (Object.keys(changes).length === 0) {
        onDone();
        return;
      }

      try {
        await update.mutateAsync({ version: base.version, ...changes });
        onDone();
      } catch (error) {
        if (!(error instanceof ApiError && error.code === 'concurrency.conflict')) {
          formApi.setErrorMap(serverErrors(error));
          return;
        }

        // Without the latest version there is nothing to merge with; the conflict itself is shown then.
        const latest = await queryClient
          .query({ ...ticketQueries.detail(opened.id), staleTime: 0 })
          .catch(() => undefined);
        if (!latest) return;

        const { merged, overlaps: found } = rebase(base, latest, value);
        formApi.reset(merged, { keepDefaultValues: true });
        setBase(latest);
        setOverlaps(found);
        update.reset();
      }
    },
  });

  return (
    <Form className="mt-5 space-y-4" onSubmit={() => form.handleSubmit()}>
      <FormError error={update.error} />
      {overlaps && (
        <ConflictNotice
          key={base.version}
          overlaps={overlaps}
          onTakeTheirs={(field) => {
            form.reset(
              { ...form.state.values, [field]: toEditForm(base)[field] },
              { keepDefaultValues: true },
            );
            setOverlaps(overlaps.filter((overlap) => overlap.field !== field));
          }}
        />
      )}
      <form.AppField name="subject">{(field) => <field.TextField label="Subject" />}</form.AppField>
      <form.AppField name="description">
        {(field) => <field.TextAreaField label="Description" rows={5} />}
      </form.AppField>
      <div className="grid gap-4 sm:grid-cols-2">
        <form.AppField name="priority">
          {(field) => (
            <field.SelectField
              label="Priority"
              options={ticketPriorities.map((priority) => ({ value: priority, label: priority }))}
            />
          )}
        </form.AppField>
        <form.AppField name="categoryId">
          {(field) => (
            <field.SelectField
              label="Category"
              placeholder="None"
              options={categories
                .filter((category) => category.departmentId === base.department.id)
                .map(({ id, name }) => ({ value: id, label: name }))}
            />
          )}
        </form.AppField>
      </div>
      <form.AppField name="dueAt">
        {(field) => <field.TextField label="Due" type="datetime-local" />}
      </form.AppField>
      <form.AppField name="tags">
        {(field) => (
          <field.TagsField label="Tags" suggestions={tags} description="Press Enter after each tag." />
        )}
      </form.AppField>
      <DialogFooter>
        <Button type="button" variant="outline" size="sm" onClick={onDone}>
          Cancel
        </Button>
        <form.AppForm>
          <form.SubmitButton
            label={overlaps ? 'Save over the latest version' : 'Save changes'}
            pendingLabel="Saving…"
            size="sm"
          />
        </form.AppForm>
      </DialogFooter>
    </Form>
  );
}

function ConflictNotice({
  overlaps,
  onTakeTheirs,
}: {
  overlaps: Overlap[];
  onTakeTheirs: (field: Overlap['field']) => void;
}) {
  const notice = useRef<HTMLDivElement>(null);

  // The dialog may be scrolled down to the button that was just pressed.
  useEffect(() => {
    notice.current?.focus();
  }, []);

  return (
    <div
      ref={notice}
      role="alert"
      tabIndex={-1}
      className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning outline-none"
    >
      <p className="font-medium">Someone else changed this ticket while you were editing.</p>
      <p>
        Nothing has been saved yet, and your text is still here. Fields you did not touch now show the latest
        values.{' '}
        {overlaps.length > 0
          ? 'These fields were changed by both of you. Saving replaces their value with yours:'
          : 'Your changes do not overlap, so you can save them.'}
      </p>
      {overlaps.length > 0 && (
        <ul className="mt-2 space-y-2">
          {overlaps.map(({ field, label, theirs }) => (
            <li key={field} className="flex items-start gap-3">
              <div className="min-w-0 flex-1">
                <p className="font-medium">{label}, their value</p>
                <p className="max-h-32 overflow-y-auto break-words whitespace-pre-wrap">{theirs}</p>
              </div>
              <Button
                type="button"
                variant="outline"
                size="xs"
                className="text-foreground"
                aria-label={`Use their ${label.toLowerCase()}`}
                onClick={() => {
                  onTakeTheirs(field);
                }}
              >
                Use theirs
              </Button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
