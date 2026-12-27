import { z } from '@/lib/zod';
import { personSchema } from '@/features/directory/schemas/directory.schemas';
import {
  historyEntrySchema,
  ticketPriorities,
  ticketStatuses,
} from '@/features/tickets/schemas/ticket.schemas';

const count = z.number();
const minutes = z.number().nullable();
const referenceSchema = z.object({ id: z.string(), name: z.string() });

export const periodSchema = z.object({
  from: z.iso.date(),
  to: z.iso.date(),
  today: z.iso.date(),
  timeZone: z.string(),
});

export const slaCountSchema = z.object({ met: count, missed: count });
export const bucketSizes = z.enum(['Hour', 'Day', 'Week', 'Month']);

export const summarySchema = z.object({
  period: periodSchema,
  created: z.object({ current: count, previous: count }),
  resolved: z.object({ current: count, previous: count }),
  averageResolutionMinutes: z.object({ current: minutes, previous: minutes }),
  /** Null for people who work in no department. */
  slaCompliance: z.object({ current: slaCountSchema, previous: slaCountSchema }).nullable(),
  open: count,
  unassigned: count,
  overdue: count,
  slaBreached: count.nullable(),
});

export const trendsSchema = z.object({
  period: periodSchema,
  bucketSize: bucketSizes,
  points: z.array(
    z.object({
      from: z.iso.date(),
      to: z.iso.date(),
      startsAt: z.string(),
      created: count,
      resolved: count,
      averageResolutionMinutes: minutes,
    }),
  ),
});

export const breakdownsSchema = z.object({
  period: periodSchema,
  total: count,
  statuses: z.array(z.object({ status: z.enum(ticketStatuses), count })),
  priorities: z.array(z.object({ priority: z.enum(ticketPriorities), count })),
  departments: z.array(z.object({ department: referenceSchema, count })),
});

export const performanceSchema = z.object({
  period: periodSchema,
  departmentIds: z.array(z.string()),
  agentCount: count,
  agents: z.array(
    z.object({ agent: personSchema, resolved: count, averageResolutionMinutes: minutes, open: count }),
  ),
});

export const workloadSchema = z.object({
  teams: z.array(
    z.object({
      department: referenceSchema,
      team: referenceSchema.nullable(),
      open: count,
      unassigned: count,
      overdue: count,
      urgent: count,
    }),
  ),
});

export const activitySchema = z.array(
  historyEntrySchema.extend({
    ticket: z.object({ id: z.string(), number: z.string(), subject: z.string() }),
  }),
);

export type SlaCount = z.infer<typeof slaCountSchema>;
export type DashboardSummary = z.infer<typeof summarySchema>;
export type DashboardTrends = z.infer<typeof trendsSchema>;
export type TrendPoint = DashboardTrends['points'][number];
export type TeamWorkload = z.infer<typeof workloadSchema>['teams'][number];
