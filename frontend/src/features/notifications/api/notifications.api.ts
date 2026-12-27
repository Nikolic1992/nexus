import { z } from '@/lib/zod';
import { pageOf } from '@/features/tickets/schemas/ticket.schemas';
import { apiRequest } from '@/lib/api';
import { notificationSchema, preferencesSchema, unreadCountSchema } from '../schemas/notification.schemas';

const noContent = z.undefined();

export interface NotificationListQuery {
  page: number;
  pageSize: number;
  unread: boolean;
}

export function fetchNotifications(query: NotificationListQuery, signal: AbortSignal) {
  return apiRequest('/notifications', { schema: pageOf(notificationSchema), query: { ...query }, signal });
}

export function fetchUnreadCount(signal: AbortSignal) {
  return apiRequest('/notifications/unread-count', { schema: unreadCountSchema, signal });
}

export function postRead(id: string) {
  return apiRequest(`/notifications/${id}/read`, { method: 'POST', schema: noContent });
}

/** Later ones stay unread, because nobody has seen them yet. */
export function postReadAll(through: string) {
  return apiRequest('/notifications/read-all', { method: 'POST', schema: noContent, body: { through } });
}

export function fetchPreferences(signal: AbortSignal) {
  return apiRequest('/notifications/preferences', { schema: preferencesSchema, signal });
}

export function putPreferences(disabled: readonly string[]) {
  return apiRequest('/notifications/preferences', {
    method: 'PUT',
    schema: preferencesSchema,
    body: { disabled },
  });
}
