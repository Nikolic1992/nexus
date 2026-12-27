import { z } from '@/lib/zod';
import {
  bucketSizes,
  performanceSchema,
  periodSchema,
  slaCountSchema,
} from '@/features/dashboard/schemas/dashboard.schemas';
import { pageOf } from '@/features/tickets/schemas/ticket.schemas';

const count = z.number();

const rowSchema = z.object({
  /** Null for tickets without a team or a category. */
  group: z.object({ id: z.string(), name: z.string() }).nullable(),
  /** The name of the department that a team or category belongs to. */
  department: z.string().nullable(),
  created: count,
  resolved: count,
  averageResolutionMinutes: z.number().nullable(),
  firstResponse: slaCountSchema,
  resolution: slaCountSchema,
  /** Now, whatever the period. */
  open: count,
});

export const serviceReportSchema = z.object({
  period: periodSchema,
  /** Of all rows, not only of this page. */
  totals: rowSchema,
  rows: pageOf(rowSchema),
});

export const agentReportSchema = z.object({
  period: periodSchema,
  rows: pageOf(performanceSchema.shape.agents.element),
});

export const trendReportSchema = z.object({
  period: periodSchema,
  bucketSize: bucketSizes,
  points: z.array(
    z.object({
      from: z.iso.date(),
      to: z.iso.date(),
      startsAt: z.string(),
      created: count,
      resolved: count,
      /** Unfinished tickets at the end of this step. */
      backlog: count,
      sla: slaCountSchema,
    }),
  ),
});

export type ServiceReport = z.infer<typeof serviceReportSchema>;
export type ServiceRow = z.infer<typeof rowSchema>;
export type AgentReport = z.infer<typeof agentReportSchema>;
export type AgentRow = AgentReport['rows']['items'][number];
export type TrendReport = z.infer<typeof trendReportSchema>;
