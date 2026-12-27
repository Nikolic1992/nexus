import { z } from '@/lib/zod';
import { articleStates } from './article.schemas';

// These match the limits on the server, which has the final word.
export const TITLE_MAX_LENGTH = 160;
const BODY_MAX_LENGTH = 20_000;

/** Stands for the whole organisation in the list of departments, where an empty choice means none yet. */
export const EVERYBODY = 'everybody';

export const articleFormSchema = z.object({
  title: z
    .string()
    .trim()
    .min(1, 'Enter a title.')
    .max(TITLE_MAX_LENGTH, `Use ${TITLE_MAX_LENGTH} characters or fewer.`),
  body: z
    .string()
    .trim()
    .min(1, 'Write the article.')
    .max(BODY_MAX_LENGTH, `Use ${BODY_MAX_LENGTH} characters or fewer.`),
  departmentId: z.string().min(1, 'Choose who it is from.'),
  categoryId: z.string(),
  state: z.enum(articleStates),
});

export type ArticleForm = z.infer<typeof articleFormSchema>;
