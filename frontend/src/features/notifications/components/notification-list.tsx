import { useMutation, useQueryClient } from '@tanstack/react-query';
import { cn } from 'cn';
import { Link } from 'react-router';
import { Timestamp } from '@/components/timestamp';
import { ActorAvatar } from '@/features/tickets/components/actor';
import { markReadOptions } from '../mutations/notification.mutations';
import { textOf } from '../notification-text';
import type { Notification } from '../schemas/notification.schemas';

interface NotificationListProps {
  items: readonly Notification[];
  /** After a ticket was chosen. */
  onOpen?: () => void;
}

/** Opening the ticket marks its notification as read. The dot does the same without opening it. */
export function NotificationList({ items, onOpen }: NotificationListProps) {
  const markRead = useMutation(markReadOptions(useQueryClient()));

  return (
    <ul aria-label="Notifications" className="divide-y">
      {items.map((item) => (
        <li
          key={item.id}
          className={cn('relative flex gap-3 px-4 py-3 hover:bg-muted/60', !item.isRead && 'bg-accent/40')}
        >
          <ActorAvatar actor={item.actor} className="mt-0.5" />
          <div className="min-w-0 flex-1 text-sm">
            <Link
              to={`/tickets/${item.ticket.id}`}
              className="block outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset"
              onClick={() => {
                if (!item.isRead) markRead.mutate(item.id);
                onOpen?.();
              }}
            >
              <span className={cn('block', !item.isRead && 'font-medium')}>
                {!item.isRead && <span className="sr-only">Unread: </span>}
                {textOf(item)}
              </span>
              <span className="block truncate text-muted-foreground">
                {item.ticket.number} {item.ticket.subject}
              </span>
            </Link>
            <Timestamp value={item.createdAt} className="text-xs text-muted-foreground" />
          </div>
          {!item.isRead && (
            <button
              type="button"
              aria-label={`Mark as read: ${textOf(item)}, ${item.ticket.number}`}
              title="Mark as read"
              className="group relative z-10 -mr-2 grid size-8 shrink-0 place-items-center rounded-md outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
              onClick={() => {
                markRead.mutate(item.id);
              }}
            >
              <span aria-hidden className="size-2 rounded-full bg-primary" />
            </button>
          )}
        </li>
      ))}
    </ul>
  );
}
