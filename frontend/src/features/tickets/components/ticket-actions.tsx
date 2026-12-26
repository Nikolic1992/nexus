import { useMutation, useQueryClient } from '@tanstack/react-query';
import { cn } from 'cn';
import {
  ChevronDownIcon,
  EllipsisVerticalIcon,
  EyeIcon,
  PencilIcon,
  Trash2Icon,
  UserRoundPlusIcon,
} from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router';
import { ConfirmDialog } from '@/components/confirm-dialog';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { statusActions } from '../labels';
import { changeStatusOptions, deleteTicketOptions, watchTicketOptions } from '../mutations/ticket.mutations';
import { withNotice } from '../notice';
import type { TicketDetail, TicketStatus } from '../schemas/ticket.schemas';
import { ActionError } from './action-error';
import { AssignDialog } from './assign-dialog';
import { EditTicketDialog } from './edit-ticket-dialog';

/** Shows only what this user can do with this ticket now. The server decided that, and checks it again. */
export function TicketActions({ ticket }: { ticket: TicketDetail }) {
  const queryClient = useQueryClient();
  const status = useMutation(changeStatusOptions(queryClient, ticket.id));
  const watch = useMutation(watchTicketOptions(queryClient, ticket.id));
  const [dialog, setDialog] = useState<'edit' | 'assign' | 'delete'>();
  const { abilities, allowedStatuses, isWatching } = ticket;

  const dialogProps = (name: NonNullable<typeof dialog>) => ({
    open: dialog === name,
    onOpenChange: (open: boolean) => {
      setDialog(open ? name : undefined);
    },
  });

  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <StatusControl
          choices={allowedStatuses}
          isPending={status.isPending}
          onChoose={(target) => {
            status.mutate({ version: ticket.version, status: target });
          }}
        />
        {abilities.assign && (
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              setDialog('assign');
            }}
          >
            <UserRoundPlusIcon aria-hidden />
            Assign
          </Button>
        )}
        {abilities.edit && (
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              setDialog('edit');
            }}
          >
            <PencilIcon aria-hidden />
            Edit
          </Button>
        )}
        <Button
          variant="outline"
          size="sm"
          aria-pressed={isWatching}
          className={cn(isWatching && 'border-primary/50 bg-accent')}
          disabled={watch.isPending}
          onClick={() => {
            watch.mutate(!isWatching);
          }}
        >
          <EyeIcon aria-hidden className={cn(isWatching && 'text-primary')} />
          Watch
        </Button>
        {abilities.delete && (
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button variant="outline" size="icon-sm" aria-label="More actions">
                <EllipsisVerticalIcon aria-hidden />
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuItem
                variant="destructive"
                onSelect={() => {
                  setDialog('delete');
                }}
              >
                <Trash2Icon aria-hidden />
                Delete ticket
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        )}
      </div>
      {(status.error ?? watch.error) && (
        <div className="basis-full">
          <ActionError error={status.error ?? watch.error} />
        </div>
      )}
      {abilities.edit && <EditTicketDialog ticket={ticket} {...dialogProps('edit')} />}
      {abilities.assign && <AssignDialog ticket={ticket} {...dialogProps('assign')} />}
      {abilities.delete && <DeleteDialog ticket={ticket} {...dialogProps('delete')} />}
    </>
  );
}

function StatusControl({
  choices,
  isPending,
  onChoose,
}: {
  choices: readonly TicketStatus[];
  isPending: boolean;
  onChoose: (status: TicketStatus) => void;
}) {
  const [only] = choices;
  if (!only) return null;

  if (choices.length === 1) {
    return (
      <Button
        size="sm"
        disabled={isPending}
        onClick={() => {
          onChoose(only);
        }}
      >
        {isPending ? 'Saving…' : statusActions[only]}
      </Button>
    );
  }

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button size="sm" disabled={isPending}>
          {isPending ? 'Saving…' : 'Change status'}
          <ChevronDownIcon aria-hidden />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="min-w-44">
        {choices.map((choice) => (
          <DropdownMenuItem
            key={choice}
            onSelect={() => {
              onChoose(choice);
            }}
          >
            {statusActions[choice]}
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

function DeleteDialog({
  ticket,
  ...props
}: {
  ticket: TicketDetail;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const navigate = useNavigate();
  const remove = useMutation(deleteTicketOptions(useQueryClient(), ticket.id));

  return (
    <ConfirmDialog
      {...props}
      title={`Delete ${ticket.number}?`}
      confirmLabel="Delete ticket"
      pendingLabel="Deleting…"
      isPending={remove.isPending}
      error={remove.error}
      onConfirm={() => {
        remove.mutate(ticket.version, {
          onSuccess: () => void navigate('/tickets', withNotice(`${ticket.number} was deleted.`)),
        });
      }}
    >
      It disappears for everyone, including {ticket.requester.displayName}. This cannot be undone in NEXUS.
    </ConfirmDialog>
  );
}
