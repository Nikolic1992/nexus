import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { BellIcon } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { Skeleton } from '@/components/ui/skeleton';
import { markAllReadOptions } from '../mutations/notification.mutations';
import { notificationQueries } from '../queries/notification.options';
import { NotificationList } from './notification-list';

const LATEST = { page: 1, pageSize: 10, unread: false };

/** The bell in the top bar. A number that could not be loaded is left out: the page itself still works. */
export function NotificationCentre() {
  const [isOpen, setIsOpen] = useState(false);
  const { data: unread } = useQuery(notificationQueries.unreadCount());
  const count = unread?.count ?? 0;
  const amount = `${count}${unread?.isMore ? '+' : ''}`;
  const close = () => {
    setIsOpen(false);
  };

  return (
    <Popover open={isOpen} onOpenChange={setIsOpen}>
      <PopoverTrigger asChild>
        <Button
          variant="ghost"
          size="icon-sm"
          className="relative"
          aria-label={count > 0 ? `Notifications, ${amount} unread` : 'Notifications'}
        >
          <BellIcon aria-hidden />
          {count > 0 && (
            <span
              aria-hidden
              className="absolute -top-0.5 -right-0.5 grid h-4 min-w-4 place-items-center rounded-full bg-primary px-1 text-[0.625rem] leading-none font-semibold text-primary-foreground tabular-nums"
            >
              {amount}
            </span>
          )}
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="end"
        aria-label="Notifications"
        className="flex max-h-[min(36rem,var(--radix-popover-content-available-height))] w-[min(26rem,calc(100vw-1.5rem))] flex-col p-0"
      >
        <Latest hasUnread={count > 0} onLeave={close} />
        <div className="flex justify-between border-t px-2 py-1.5">
          <Button asChild variant="ghost" size="sm">
            <Link to="/notifications" onClick={close}>
              See all
            </Link>
          </Button>
          <Button asChild variant="ghost" size="sm">
            <Link to="/notifications?settings=open" onClick={close}>
              Settings
            </Link>
          </Button>
        </div>
      </PopoverContent>
    </Popover>
  );
}

/** Asked for when the bell is pressed, not before. */
function Latest({ hasUnread, onLeave }: { hasUnread: boolean; onLeave: () => void }) {
  const { data, error, isFetching, refetch } = useQuery(notificationQueries.list(LATEST));
  const markAll = useMutation(markAllReadOptions(useQueryClient()));
  const newest = data?.items[0];

  return (
    <>
      <div className="flex min-h-11 items-center justify-between gap-3 border-b px-4 py-1.5">
        <h2 className="font-medium">Notifications</h2>
        {newest && hasUnread && (
          <Button
            variant="ghost"
            size="xs"
            disabled={markAll.isPending}
            onClick={() => {
              markAll.mutate(newest.createdAt);
            }}
          >
            Mark all as read
          </Button>
        )}
      </div>
      <div className="min-h-0 flex-1 overflow-y-auto">
        <FormError error={markAll.error} />
        {error ? (
          <div className="p-3">
            <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
          </div>
        ) : !data ? (
          <div role="status" className="space-y-3 p-4">
            <span className="sr-only">Loading notifications</span>
            <Skeleton className="h-9 w-full" />
            <Skeleton className="h-9 w-full" />
            <Skeleton className="h-9 w-full" />
          </div>
        ) : data.items.length === 0 ? (
          <p className="px-6 py-10 text-center text-sm text-balance text-muted-foreground">
            Nothing yet. News about your tickets will appear here.
          </p>
        ) : (
          <NotificationList items={data.items} onOpen={onLeave} />
        )}
      </div>
    </>
  );
}
