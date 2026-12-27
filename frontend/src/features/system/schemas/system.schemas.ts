import { z } from '@/lib/zod';

export const healthStatusSchema = z.enum(['Healthy', 'Degraded', 'Unhealthy']);

export const systemStatusSchema = z.object({
  status: healthStatusSchema,
  version: z.string(),
  checkedAt: z.iso.datetime({ offset: true }),
  components: z.array(
    z.object({
      name: z.string(),
      status: healthStatusSchema,
      durationMs: z.number().nonnegative(),
    }),
  ),
});

export type HealthStatus = z.infer<typeof healthStatusSchema>;
export type SystemStatus = z.infer<typeof systemStatusSchema>;
