import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import {
  fetchNotifications,
  fetchPreferences,
  fetchUnreadCount,
  type NotificationListQuery,
} from '../api/notifications.api';
import { notificationKeys } from './notification.keys';

/** One small request a minute, and none while the tab is hidden (ADR 0010). */
const ASK_EVERY = 60_000;

export const notificationQueries = {
  list: (query: NotificationListQuery) =>
    queryOptions({
      queryKey: notificationKeys.list(query),
      queryFn: ({ signal }) => fetchNotifications(query, signal),
      placeholderData: keepPreviousData,
      staleTime: 0,
    }),
  unreadCount: () =>
    queryOptions({
      queryKey: notificationKeys.unreadCount(),
      queryFn: ({ signal }) => fetchUnreadCount(signal),
      refetchInterval: ASK_EVERY,
      // Somebody who comes back to the tab sees the present, but switching back and forth asks once.
      staleTime: 15_000,
      refetchOnWindowFocus: true,
    }),
  preferences: () =>
    queryOptions({
      queryKey: notificationKeys.preferences(),
      queryFn: ({ signal }) => fetchPreferences(signal),
    }),
};
