import { z } from '@/lib/zod';

const reference = z.object({ id: z.string(), name: z.string() });

export const articleStates = ['Draft', 'Published'] as const;

const shared = {
  id: z.string(),
  title: z.string(),
  /** Null for an article that concerns the whole organisation. */
  department: reference.nullable(),
  category: reference.nullable(),
  state: z.enum(articleStates),
  /** Who wrote the first version. */
  author: z.object({ id: z.string(), displayName: z.string() }),
  publishedAt: z.string().nullable(),
  updatedAt: z.string(),
  mayChange: z.boolean(),
};

export const articleListItemSchema = z.object(shared);

export const articleSchema = z.object({
  ...shared,
  /** Markdown that somebody typed. Only the component for it may display this. */
  body: z.string(),
  createdAt: z.string(),
  version: z.number(),
});

export const articleSuggestionsSchema = z.array(z.object({ id: z.string(), title: z.string() }));

export const articleAbilitiesSchema = z.object({
  /** For at least one department. */
  write: z.boolean(),
  /** For the whole organisation. */
  writeForEverybody: z.boolean(),
});

export type ArticleState = (typeof articleStates)[number];
export type ArticleListItem = z.infer<typeof articleListItemSchema>;
export type Article = z.infer<typeof articleSchema>;
export type ArticleAbilities = z.infer<typeof articleAbilitiesSchema>;
