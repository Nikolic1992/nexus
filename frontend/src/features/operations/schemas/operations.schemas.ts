import { z } from '@/lib/zod';
import { personSchema } from '@/features/directory/schemas/directory.schemas';

export const auditEntrySchema = z.object({
  id: z.string(),
  occurredAt: z.string(),
  /** Null for what NEXUS did by itself. */
  actor: personSchema.nullable(),
  /** Such as "sla_policy.changed". */
  action: z.string(),
  entityType: z.string(),
  entityId: z.string(),
  /** What it was called then. */
  entityName: z.string().nullable(),
  changes: z.array(z.object({ field: z.string(), from: z.string().nullable(), to: z.string().nullable() })),
});

export const failedWorkSchema = z.object({
  id: z.string(),
  queue: z.string(),
  type: z.string(),
  /** Null when this user cannot see it, or it no longer exists. */
  ticket: z.object({ id: z.string(), number: z.string(), subject: z.string() }).nullable(),
  lastError: z.string().nullable(),
  occurredAt: z.string(),
  failedAt: z.string(),
});

export const retryResultSchema = z.object({ retried: z.number() });

export type AuditEntry = z.infer<typeof auditEntrySchema>;
export type FailedWork = z.infer<typeof failedWorkSchema>;
