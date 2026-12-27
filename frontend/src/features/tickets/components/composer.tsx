import { useMutation, useQueryClient } from '@tanstack/react-query';
import { cn } from 'cn';
import { LockIcon, ReplyIcon } from 'lucide-react';
import { RadioGroup } from 'radix-ui';
import { type KeyboardEvent, useState } from 'react';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import type { Person } from '@/features/directory/schemas/directory.schemas';
import { mentionedIn } from '../mentions';
import { sendMessageOptions } from '../mutations/ticket.mutations';
import { messageSchema } from '../schemas/ticket-form.schemas';
import type { TicketDetail } from '../schemas/ticket.schemas';
import { useIdempotencyKey } from '../use-idempotency-key';
import { FailedFiles } from './failed-files';
import { FilePicker } from './file-picker';
import { NoteField } from './note-field';

type Mode = 'reply' | 'note';

/**
 * Starts as a public reply. In note mode the whole composer changes colour and its button says what will
 * happen, so nobody publishes a remark that was meant for colleagues.
 */
export function Composer({ ticket }: { ticket: TicketDetail }) {
  const [mode, setMode] = useState<Mode>('reply');
  const [files, setFiles] = useState<File[]>([]);
  const send = useMutation(sendMessageOptions(useQueryClient(), ticket.id));
  const idempotency = useIdempotencyKey();
  const [mentioned, setMentioned] = useState<Person[]>([]);
  const isInternal = mode === 'note' && ticket.abilities.writeNotes;

  const form = useAppForm({
    defaultValues: { body: '' },
    onSubmit: async ({ value, formApi }) => {
      const text = messageSchema.parse(value.body);
      const mentions = isInternal ? mentionedIn(text, mentioned) : [];
      const body = { body: text, isInternal, ...(mentions.length > 0 && { mentions }) };
      try {
        await send.mutateAsync({ body, key: idempotency.keyFor(body), files });
        idempotency.finish();
        setFiles([]);
        setMode('reply');
        setMentioned([]);
        formApi.reset();
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  function submitOnShortcut(event: KeyboardEvent) {
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      void form.handleSubmit();
    }
  }

  return (
    <Form
      aria-label={isInternal ? 'Write an internal note' : 'Write a reply'}
      className={cn(
        'space-y-3 rounded-lg border p-4 transition-colors',
        isInternal ? 'border-dashed border-tone-warning-solid/60 bg-tone-warning-surface/60' : 'bg-card',
      )}
      onKeyDown={submitOnShortcut}
      onSubmit={() => form.handleSubmit()}
    >
      {ticket.abilities.writeNotes && (
        <RadioGroup.Root
          aria-label="Who can read this"
          value={mode}
          onValueChange={(value) => {
            setMode(value === 'note' ? 'note' : 'reply');
          }}
          className="inline-flex rounded-md border bg-background p-0.5"
        >
          <ModeOption value="reply" icon={ReplyIcon} label="Public reply" />
          <ModeOption value="note" icon={LockIcon} label="Internal note" />
        </RadioGroup.Root>
      )}
      <FormError error={send.error} />
      <FailedFiles files={send.data?.failedFiles ?? []} />
      <form.AppField name="body" validators={{ onSubmit: messageSchema }}>
        {(field) =>
          isInternal ? (
            <NoteField
              ticketId={ticket.id}
              label="Internal note"
              rows={3}
              description={`Only people who handle ${ticket.department.name} tickets can read this. The requester will not see it. Type @ to notify a colleague.`}
              mentioned={mentioned}
              onMention={(person) => {
                setMentioned((people) => [...people, person]);
              }}
            />
          ) : (
            <field.TextAreaField
              label="Reply"
              rows={3}
              description={
                ticket.abilities.writeNotes
                  ? `${ticket.requester.displayName} will see this.`
                  : `${ticket.department.name} will see this.`
              }
            />
          )
        }
      </form.AppField>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <FilePicker files={files} onChange={setFiles} />
        <form.AppForm>
          <form.SubmitButton
            size="sm"
            label={isInternal ? 'Add internal note' : 'Send reply'}
            pendingLabel={isInternal ? 'Adding…' : 'Sending…'}
            title="Ctrl+Enter"
            aria-keyshortcuts="Control+Enter Meta+Enter"
            className={cn(isInternal && 'bg-tone-warning text-tone-warning-surface hover:bg-tone-warning/90')}
          />
          <form.LeaveGuard what={isInternal ? 'Your note' : 'Your reply'} hasMore={files.length > 0} />
        </form.AppForm>
      </div>
    </Form>
  );
}

function ModeOption({ value, icon: Icon, label }: { value: Mode; icon: typeof LockIcon; label: string }) {
  return (
    <RadioGroup.Item
      value={value}
      className={cn(
        'inline-flex h-7 items-center gap-1.5 rounded-sm px-2.5 text-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring data-[state=checked]:font-medium',
        value === 'note'
          ? 'data-[state=checked]:bg-tone-warning-surface data-[state=checked]:text-tone-warning'
          : 'data-[state=checked]:bg-accent data-[state=checked]:text-accent-foreground',
      )}
    >
      <Icon aria-hidden className="size-3.5" />
      {label}
    </RadioGroup.Item>
  );
}
