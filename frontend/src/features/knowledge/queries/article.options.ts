import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import {
  type ArticleListQuery,
  fetchArticle,
  fetchArticleAbilities,
  fetchArticles,
  fetchArticleSuggestions,
} from '../api/articles.api';
import { articleKeys } from './article.keys';

/** From here on a subject can say what it is about. */
const SHORTEST_SUBJECT = 3;

export const articleQueries = {
  list: (query: ArticleListQuery) =>
    queryOptions({
      queryKey: articleKeys.list(query),
      queryFn: ({ signal }) => fetchArticles(query, signal),
      placeholderData: keepPreviousData,
    }),
  article: (id: string) =>
    queryOptions({
      queryKey: articleKeys.item(id),
      queryFn: ({ signal }) => fetchArticle(id, signal),
    }),
  /** Help on the side: it is asked for once, and nobody is told when it fails. */
  suggestions: (subject: string) =>
    queryOptions({
      queryKey: articleKeys.suggestions(subject),
      queryFn: ({ signal }) => fetchArticleSuggestions(subject, signal),
      enabled: subject.length >= SHORTEST_SUBJECT,
      placeholderData: (previous) => (subject.length >= SHORTEST_SUBJECT ? previous : undefined),
      staleTime: 60_000,
      retry: false,
    }),
  abilities: () =>
    queryOptions({
      queryKey: articleKeys.abilities(),
      queryFn: ({ signal }) => fetchArticleAbilities(signal),
    }),
};
