import { useMutation, useQueryClient } from '@tanstack/react-query';
import { XIcon } from 'lucide-react';
import { Link } from 'react-router';
import { z } from '@/lib/zod';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { Button } from '@/components/ui/button';
import { addRelatedOptions, removeRelatedOptions } from '../mutations/ticket.mutations';
import type { TicketDetail } from '../schemas/ticket.schemas';
import { ActionError } from './action-error';
import { TicketStatusBadge } from './ticket-badges';

const formSchema = z.object({
  number: z
    .string()
    .trim()
    .regex(/^(nex-|#)?0*[1-9]\d*$/i, 'Enter a number such as NEX-000128.'),
});

export function RelatedTickets({ ticket }: { ticket: TicketDetail }) {
  const queryClient = useQueryClient();
  const add = useMutation(addRelatedOptions(queryClient, ticket.id));
  const remove = useMutation(removeRelatedOptions(queryClient, ticket.id));
  const mayEdit = ticket.abilities.edit;

  const form = useAppForm({
    defaultValues: { number: '' },
    validators: { onSubmit: formSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        await add.mutateAsync(formSchema.parse(value).number);
        formApi.reset();
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  if (ticket.relatedTickets.length === 0 && !mayEdit) return null;

  return (
    <section aria-labelledby="related-heading" className="space-y-3 px-4 py-4">
      <h2 id="related-heading" className="text-sm font-semibold">
        Related tickets
      </h2>
      {ticket.relatedTickets.length > 0 && (
        <ul className="space-y-3 text-sm">
          {ticket.relatedTickets.map((related) => (
            <li key={related.id} className="flex items-start gap-2">
              <div className="min-w-0 flex-1 space-y-1">
                <Link
                  to={`/tickets/${related.id}`}
                  className="block rounded-sm font-medium break-words underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
                >
                  <span className="font-mono font-normal text-muted-foreground">{related.number}</span>{' '}
                  {related.subject}
                </Link>
                <TicketStatusBadge status={related.status} />
              </div>
              {mayEdit && (
                <Button
                  variant="ghost"
                  size="icon-xs"
                  aria-label={`Remove the link to ${related.number}`}
                  disabled={remove.isPending}
                  onClick={() => {
                    remove.mutate(related.id);
                  }}
                >
                  <XIcon aria-hidden />
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
      <ActionError error={remove.error} />
      {mayEdit && (
        <Form aria-label="Link a ticket" className="space-y-2" onSubmit={() => form.handleSubmit()}>
          <ActionError error={add.error} />
          <form.AppField name="number">
            {(field) => <field.TextField label="Link a ticket by number" autoComplete="off" />}
          </form.AppField>
          <form.AppForm>
            <form.SubmitButton label="Link ticket" pendingLabel="Linking…" size="sm" variant="outline" />
          </form.AppForm>
        </Form>
      )}
    </section>
  );
}
