import type { ArticleListQuery } from '../api/articles.api';

export const articleKeys = {
  all: ['articles'] as const,
  list: (query: ArticleListQuery) => [...articleKeys.all, 'list', query] as const,
  item: (id: string) => [...articleKeys.all, 'item', id] as const,
  suggestions: (subject: string) => [...articleKeys.all, 'suggestions', subject] as const,
  abilities: () => [...articleKeys.all, 'abilities'] as const,
};
