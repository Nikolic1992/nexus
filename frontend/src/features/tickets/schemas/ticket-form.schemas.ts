import { z } from '@/lib/zod';
import { ticketPriorities } from './ticket.schemas';

// These match the limits on the server, which has the final word.
export const SUBJECT_MAX_LENGTH = 160;
const TEXT_MAX_LENGTH = 20_000;
export const MAX_TAGS = 10;
const TAG_PATTERN = /^[\p{L}\p{N}][\p{L}\p{M}\p{N} ._-]{0,29}$/u;

const subject = z
  .string()
  .trim()
  .min(1, 'Enter a subject.')
  .max(SUBJECT_MAX_LENGTH, `Use ${SUBJECT_MAX_LENGTH} characters or fewer.`);
const text = (whenEmpty: string) =>
  z.string().trim().min(1, whenEmpty).max(TEXT_MAX_LENGTH, 'Use 20,000 characters or fewer.');
const description = text('Describe the request.');
const priority = z.enum(ticketPriorities);
// Checked as a whole, because one input shows the message for all tags.
const tags = z
  .array(z.string())
  .max(MAX_TAGS, `Use ${MAX_TAGS} tags or fewer.`)
  .refine((names) => names.every((name) => TAG_PATTERN.test(name)), {
    error: 'Use letters, digits, spaces, dots, dashes or underscores, up to 30 characters per tag.',
  });

/** The fields as the form holds them: an empty string stands for "nothing chosen". */
export const createTicketFormSchema = z.object({
  subject,
  description,
  departmentId: z.string().min(1, 'Choose a department.'),
  categoryId: z.string(),
  priority,
  requesterId: z.string(),
  teamId: z.string(),
  assigneeId: z.string(),
  dueAt: z.string(),
  tags,
});

export const editTicketFormSchema = z.object({
  subject,
  description,
  priority,
  categoryId: z.string(),
  dueAt: z.string(),
  tags,
});

export const messageSchema = text('Write a message.');

export type CreateTicketForm = z.infer<typeof createTicketFormSchema>;
export type EditTicketForm = z.infer<typeof editTicketFormSchema>;
