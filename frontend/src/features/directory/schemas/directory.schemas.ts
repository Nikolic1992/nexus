import { z } from 'zod';

export const departmentsSchema = z.array(
  z.object({
    id: z.string(),
    key: z.string(),
    name: z.string(),
    description: z.string().nullable(),
    /** This user handles the department's tickets, and may assign and schedule them. */
    worksHere: z.boolean(),
  }),
);

export const departmentItemsSchema = z.array(
  z.object({ id: z.string(), departmentId: z.string(), name: z.string() }),
);

export const personSchema = z.object({ id: z.string(), displayName: z.string() });
export const requesterSchema = personSchema.extend({ email: z.string() });

export type Person = z.infer<typeof personSchema>;
export type Requester = z.infer<typeof requesterSchema>;
