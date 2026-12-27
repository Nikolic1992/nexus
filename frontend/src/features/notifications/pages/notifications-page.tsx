import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { SettingsIcon } from 'lucide-react';
import { useSearchParams } from 'react-router';
import { Pagination } from '@/components/data-table/pagination';
import { ErrorState } from '@/components/error-state';
import { FormError } from '@/components/form/form-error';
import { Page } from '@/components/layout/page';
import { useManagedList } from '@/components/managed/use-managed-list';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { NotificationList } from '../components/notification-list';
import { PreferencesDialog } from '../components/preferences-dialog';
import { markAllReadOptions } from '../mutations/notification.mutations';
import { notificationQueries } from '../queries/notification.options';

const views = [
  { value: 'all', label: 'All' },
  { value: 'unread', label: 'Unread' },
] as const;

/** Everything from the last 90 days. */
export function NotificationsPage() {
  const [params, setParams] = useSearchParams();
  const [list, changeList, filters] = useManagedList([], { show: (value) => value === 'unread' });
  const isUnread = filters.show.length > 0;
  const { data, error, isFetching, isPlaceholderData, refetch } = useQuery(
    notificationQueries.list({ page: list.page, pageSize: list.pageSize, unread: isUnread }),
  );
  const { data: unread } = useQuery(notificationQueries.unreadCount());
  const markAll = useMutation(markAllReadOptions(useQueryClient()));
  // The first page begins with the newest one. Further back, everything up to the page has not been seen.
  const newest = list.page === 1 ? data?.items[0] : undefined;

  return (
    <Page
      title="Notifications"
      description="What happened to your tickets. Notifications are removed after 90 days."
      actions={
        <>
          {newest && (unread?.count ?? 0) > 0 && (
            <Button
              variant="outline"
              size="sm"
              disabled={markAll.isPending}
              onClick={() => {
                markAll.mutate(newest.createdAt);
              }}
            >
              Mark all as read
            </Button>
          )}
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              setParams((current) => {
                current.set('settings', 'open');
                return current;
              });
            }}
          >
            <SettingsIcon aria-hidden />
            Settings
          </Button>
        </>
      }
    >
      <FormError error={markAll.error} />
      <div role="group" aria-label="Show" className="mb-4 inline-flex rounded-md bg-muted p-0.5">
        {views.map(({ value, label }) => (
          <button
            key={value}
            type="button"
            aria-pressed={isUnread === (value === 'unread')}
            className="h-7 rounded-[5px] px-3 text-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring aria-pressed:bg-card aria-pressed:font-medium aria-pressed:text-foreground aria-pressed:shadow-xs dark:aria-pressed:bg-accent"
            onClick={() => {
              changeList({}, { show: value === 'unread' ? ['unread'] : [] });
            }}
          >
            {label}
          </button>
        ))}
      </div>
      {error ? (
        <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
      ) : !data ? (
        <div role="status" className="space-y-3">
          <span className="sr-only">Loading notifications</span>
          <Skeleton className="h-14 w-full" />
          <Skeleton className="h-14 w-full" />
          <Skeleton className="h-14 w-full" />
        </div>
      ) : data.items.length === 0 ? (
        <div role="status" className="rounded-lg border border-dashed px-6 py-14 text-center">
          <h2 className="font-medium">
            {data.totalCount > 0
              ? 'This page is empty'
              : isUnread
                ? 'You have read everything'
                : 'Nothing yet'}
          </h2>
          <p className="mx-auto mt-1 max-w-md text-muted-foreground">
            {data.totalCount > 0
              ? 'The list has become shorter since this address was opened.'
              : isUnread
                ? 'New ones appear here and at the bell above.'
                : 'You hear about tickets that you asked for, work on or watch.'}
          </p>
          {data.totalCount > 0 && (
            <Button
              variant="outline"
              size="sm"
              className="mt-4"
              onClick={() => {
                changeList({ page: 1 });
              }}
            >
              Go to the first page
            </Button>
          )}
        </div>
      ) : (
        <div aria-busy={isPlaceholderData} className="rounded-lg border bg-card">
          <NotificationList items={data.items} />
          <Pagination
            page={data.page}
            pageSize={data.pageSize}
            totalCount={data.totalCount}
            onPageChange={(page) => {
              changeList({ page });
            }}
            onPageSizeChange={(pageSize) => {
              changeList({ pageSize });
            }}
          />
        </div>
      )}
      {params.get('settings') === 'open' && (
        <PreferencesDialog
          onClose={() => {
            setParams(
              (current) => {
                current.delete('settings');
                return current;
              },
              { replace: true },
            );
          }}
        />
      )}
    </Page>
  );
}
