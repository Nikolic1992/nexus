import { z } from '@/lib/zod';
import { personSchema } from '@/features/directory/schemas/directory.schemas';
import { slaKinds, ticketPriorities } from '@/features/tickets/schemas/ticket.schemas';

/** In the order of a working week. */
export const weekDays = [
  'Monday',
  'Tuesday',
  'Wednesday',
  'Thursday',
  'Friday',
  'Saturday',
  'Sunday',
] as const;
export const escalationTriggers = ['Approaching', 'Breached'] as const;

const referenceSchema = z.object({ id: z.string(), name: z.string() });
const prioritySchema = z.enum(ticketPriorities);

const periodSchema = z.object({ day: z.enum(weekDays), opensAt: z.string(), closesAt: z.string() });

const holidaySchema = z.object({ id: z.string(), date: z.iso.date(), name: z.string() });

export const businessHoursSchema = z.object({
  id: z.string(),
  name: z.string(),
  timeZone: z.string(),
  periods: z.array(periodSchema),
  /** By date. */
  holidays: z.array(holidaySchema),
  policyCount: z.number(),
  version: z.number(),
  updatedAt: z.string(),
});

export const slaPolicySchema = z.object({
  id: z.string(),
  name: z.string(),
  /** Null for the policy of every department without one of its own. */
  department: referenceSchema.nullable(),
  businessHours: referenceSchema,
  warningPercent: z.number(),
  targets: z.array(
    z.object({
      priority: prioritySchema,
      firstResponseMinutes: z.number().nullable(),
      resolutionMinutes: z.number().nullable(),
    }),
  ),
  escalations: z.array(
    z.object({
      kind: z.enum(slaKinds),
      trigger: z.enum(escalationTriggers),
      team: referenceSchema.nullable(),
      priority: prioritySchema.nullable(),
      /** Why it cannot work at present. */
      problem: z.string().nullable(),
    }),
  ),
  version: z.number(),
  updatedAt: z.string(),
});

const outcomeSchema = z.enum(['Applied', 'Unchanged', 'Failed']);

export const workflowRuleSchema = z.object({
  id: z.string(),
  name: z.string(),
  isActive: z.boolean(),
  position: z.number(),
  department: referenceSchema.nullable(),
  category: referenceSchema.nullable(),
  /** Empty for every priority. */
  priorities: z.array(prioritySchema),
  team: referenceSchema.nullable(),
  assignee: personSchema.nullable(),
  setPriority: prioritySchema.nullable(),
  /** Why it cannot work at present. */
  problem: z.string().nullable(),
  lastRun: z.object({ outcome: outcomeSchema, occurredAt: z.string() }).nullable(),
  version: z.number(),
  updatedAt: z.string(),
});

export const ruleRunSchema = z.object({
  id: z.string(),
  /** Null when this user cannot see the ticket. */
  ticket: z.object({ id: z.string(), number: z.string(), subject: z.string() }).nullable(),
  outcome: outcomeSchema,
  detail: z.string().nullable(),
  occurredAt: z.string(),
});

export type WeekDay = (typeof weekDays)[number];
export type WorkingPeriod = z.infer<typeof periodSchema>;
export type Holiday = z.infer<typeof holidaySchema>;
export type BusinessHours = z.infer<typeof businessHoursSchema>;
export type SlaPolicy = z.infer<typeof slaPolicySchema>;
export type WorkflowRule = z.infer<typeof workflowRuleSchema>;
export type RuleRun = z.infer<typeof ruleRunSchema>;
export type RunOutcome = z.infer<typeof outcomeSchema>;
