import { z } from '@/lib/zod';
import { personSchema } from '@/features/directory/schemas/directory.schemas';

export const notificationSchema = z.object({
  id: z.string(),
  /** A plain string, so that a new kind does not break a tab that was opened before the release. */
  kind: z.string(),
  ticket: z.object({ id: z.string(), number: z.string(), subject: z.string() }),
  /** Null for what NEXUS did by itself. */
  actor: personSchema.nullable(),
  changes: z.array(z.object({ field: z.string(), from: z.string().nullable(), to: z.string().nullable() })),
  isRead: z.boolean(),
  createdAt: z.string(),
});

export const unreadCountSchema = z.object({
  count: z.number(),
  /** The server stops counting at some point. */
  isMore: z.boolean(),
});

export const preferencesSchema = z.array(z.object({ kind: z.string(), isEnabled: z.boolean() }));

export type Notification = z.infer<typeof notificationSchema>;
export type NotificationPreference = z.infer<typeof preferencesSchema>[number];
