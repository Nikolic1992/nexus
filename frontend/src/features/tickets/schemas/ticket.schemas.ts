import { z } from '@/lib/zod';
import { personSchema, requesterSchema } from '@/features/directory/schemas/directory.schemas';

export const ticketStatuses = [
  'New',
  'Open',
  'Reopened',
  'InProgress',
  'PendingCustomer',
  'PendingInternal',
  'Resolved',
  'Closed',
] as const;
/** What the API counts as open: everything that still needs work. */
export const unfinishedStatuses = ticketStatuses.filter(
  (status) => status !== 'Resolved' && status !== 'Closed',
);
export const ticketPriorities = ['Critical', 'High', 'Medium', 'Low'] as const;

/** Worst first. */
export const slaStates = ['Breached', 'AtRisk', 'OnTrack', 'Paused'] as const;
export const slaKinds = ['FirstResponse', 'Resolution'] as const;

const statusSchema = z.enum(ticketStatuses);
const prioritySchema = z.enum(ticketPriorities);
const slaStateSchema = z.enum(slaStates);
const slaKindSchema = z.enum(slaKinds);
const referenceSchema = z.object({ id: z.string(), name: z.string() });

const slaSchema = z.object({
  state: slaStateSchema,
  kind: slaKindSchema,
  dueAt: z.string().nullable(),
  /** Working time that is left while the clock is paused. */
  remainingMinutes: z.number().nullable(),
});

const slaTargetSchema = slaSchema.extend({
  /** Null once the target is completed. */
  state: slaStateSchema.nullable(),
  isMissed: z.boolean(),
  targetMinutes: z.number(),
  completedAt: z.string().nullable(),
});

export const ticketListItemSchema = z.object({
  id: z.string(),
  number: z.string(),
  subject: z.string(),
  status: statusSchema,
  priority: prioritySchema,
  department: referenceSchema,
  team: referenceSchema.nullable(),
  requester: personSchema,
  assignee: personSchema.nullable(),
  dueAt: z.string().nullable(),
  /** The target to look at first. Null without one, and for people who do not work on the ticket. */
  sla: slaSchema.nullable(),
  createdAt: z.string(),
  updatedAt: z.string(),
  version: z.number(),
});

export const attachmentSchema = z.object({
  id: z.string(),
  commentId: z.string().nullable(),
  fileName: z.string(),
  contentType: z.string(),
  sizeBytes: z.number(),
  isInternal: z.boolean(),
  uploadedBy: personSchema,
  createdAt: z.string(),
});

export const ticketDetailSchema = ticketListItemSchema.extend({
  description: z.string(),
  category: referenceSchema.nullable(),
  requester: requesterSchema,
  /** Null for people who do not work on the ticket. */
  sla: z.array(slaTargetSchema).nullable(),
  resolvedAt: z.string().nullable(),
  closedAt: z.string().nullable(),
  tags: z.array(z.string()),
  relatedTickets: z.array(
    z.object({ id: z.string(), number: z.string(), subject: z.string(), status: statusSchema }),
  ),
  attachments: z.array(attachmentSchema),
  isWatching: z.boolean(),
  /** Decided by the server, from the lifecycle and from what this user may do. */
  allowedStatuses: z.array(statusSchema),
  abilities: z.object({
    edit: z.boolean(),
    assign: z.boolean(),
    reply: z.boolean(),
    writeNotes: z.boolean(),
    delete: z.boolean(),
  }),
});

export const commentSchema = z.object({
  id: z.string(),
  author: personSchema,
  body: z.string(),
  isInternal: z.boolean(),
  createdAt: z.string(),
});

export const historyEntrySchema = z.object({
  id: z.string(),
  /** Null for what NEXUS did by itself. */
  actor: personSchema.nullable(),
  // Plain text, so that an action added on the server does not break the whole list.
  action: z.string(),
  isInternal: z.boolean(),
  changes: z.array(z.object({ field: z.string(), from: z.string().nullable(), to: z.string().nullable() })),
  occurredAt: z.string(),
});

/** What became of each ticket of a bulk change. */
export const bulkResultSchema = z.object({
  total: z.number(),
  changed: z.number(),
  unchanged: z.number(),
  failures: z.array(
    z.object({
      id: z.string(),
      /** Missing when this user cannot see the ticket. */
      number: z.string().nullable(),
      subject: z.string().nullable(),
      code: z.string(),
      reason: z.string(),
    }),
  ),
});

export const queueSchema = z.object({
  department: referenceSchema,
  /** Null for the tickets that no team has yet. */
  team: referenceSchema.nullable(),
  open: z.number(),
  unassigned: z.number(),
  overdue: z.number(),
  urgent: z.number(),
  waitingSince: z.string().nullable(),
});

const manySchema = z.array(z.string()).default([]);
const daySchema = z.string().nullish();

/**
 * The filters of the list as bodies carry them. Strict, because a filter that this version does not know
 * would otherwise be dropped without a word.
 */
export const criteriaSchema = z.strictObject({
  search: z.string().nullish(),
  status: z.array(statusSchema).default([]),
  priority: z.array(prioritySchema).default([]),
  departmentId: manySchema,
  teamId: manySchema,
  categoryId: manySchema,
  assignee: manySchema,
  tag: manySchema,
  sla: z.array(slaStateSchema).default([]),
  requester: z.string().nullish(),
  watching: z.boolean().default(false),
  overdue: z.boolean().default(false),
  dueSoon: z.boolean().default(false),
  createdFrom: daySchema,
  createdTo: daySchema,
  resolvedFrom: daySchema,
  resolvedTo: daySchema,
});

export const savedViewSchema = z.object({
  id: z.string(),
  name: z.string(),
  /** Null when the filters no longer exist, on the server or in this version of the app. */
  filter: criteriaSchema.nullable().catch(null),
  sort: z.string().nullable(),
});

export function pageOf<T extends z.ZodType>(item: T) {
  return z.object({
    items: z.array(item),
    page: z.number(),
    pageSize: z.number(),
    totalCount: z.number(),
  });
}

export type TicketStatus = z.infer<typeof statusSchema>;
export type TicketPriority = z.infer<typeof prioritySchema>;
export type SlaState = z.infer<typeof slaStateSchema>;
export type SlaKind = z.infer<typeof slaKindSchema>;
export type TicketSla = z.infer<typeof slaSchema>;
export type SlaTarget = z.infer<typeof slaTargetSchema>;
export type TicketListItem = z.infer<typeof ticketListItemSchema>;
export type TicketDetail = z.infer<typeof ticketDetailSchema>;
export type TicketAttachment = z.infer<typeof attachmentSchema>;
export type TicketComment = z.infer<typeof commentSchema>;
export type BulkResult = z.infer<typeof bulkResultSchema>;
export type TicketQueue = z.infer<typeof queueSchema>;
export type SavedCriteria = z.infer<typeof criteriaSchema>;
export type SavedView = z.infer<typeof savedViewSchema>;
export type HistoryEntry = z.infer<typeof historyEntrySchema>;
