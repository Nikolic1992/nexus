import { z } from '@/lib/zod';

// These match the limits on the server, which has the final word.
export const NAME_MAX_LENGTH = 80;
export const KEY_MAX_LENGTH = 12;
const DESCRIPTION_MAX_LENGTH = 400;

const name = z
  .string()
  .trim()
  .min(1, 'Enter a name.')
  .max(NAME_MAX_LENGTH, `Use ${NAME_MAX_LENGTH} characters or fewer.`);

export const departmentFormSchema = z.object({
  key: z
    .string()
    .trim()
    .min(1, 'Enter a short code, such as IT.')
    .max(KEY_MAX_LENGTH, `Use ${KEY_MAX_LENGTH} characters or fewer.`)
    .regex(/^[A-Za-z\d]*$/, 'Use letters and digits only.'),
  name,
  description: z
    .string()
    .trim()
    .max(DESCRIPTION_MAX_LENGTH, `Use ${DESCRIPTION_MAX_LENGTH} characters or fewer.`),
  isActive: z.boolean(),
});

/** For a team or a category. */
export const inDepartmentFormSchema = z.object({
  departmentId: z.string().min(1, 'Choose a department.'),
  name,
  isActive: z.boolean(),
});

export type DepartmentForm = z.infer<typeof departmentFormSchema>;
export type InDepartmentForm = z.infer<typeof inDepartmentFormSchema>;
