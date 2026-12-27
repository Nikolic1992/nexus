import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import { postRead, postReadAll, putPreferences } from '../api/notifications.api';
import { notificationKeys } from '../queries/notification.keys';

function refresh(queryClient: QueryClient) {
  void queryClient.invalidateQueries({ queryKey: notificationKeys.unreadCount() });
  return queryClient.invalidateQueries({ queryKey: notificationKeys.lists() });
}

export function markReadOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (id: string) => postRead(id),
    onSettled: () => refresh(queryClient),
  });
}

export function markAllReadOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (through: string) => postReadAll(through),
    onSettled: () => refresh(queryClient),
  });
}

export function savePreferencesOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (disabled: readonly string[]) => putPreferences(disabled),
    onSuccess: (preferences) => {
      queryClient.setQueryData(notificationKeys.preferences(), preferences);
    },
  });
}
