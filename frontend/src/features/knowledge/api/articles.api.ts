import { z } from '@/lib/zod';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import { pageOf } from '@/features/tickets/schemas/ticket.schemas';
import { apiRequest } from '@/lib/api';
import {
  articleAbilitiesSchema,
  articleListItemSchema,
  articleSchema,
  type ArticleState,
  articleSuggestionsSchema,
} from '../schemas/article.schemas';

const noContent = z.undefined();

export interface ArticleListQuery extends ManagedListQuery {
  search?: string;
  /** An identifier, or "none" for articles that concern the whole organisation. */
  departmentId?: string;
  categoryId?: string;
  state?: string;
}

export interface ArticleBody {
  title: string;
  body: string;
  departmentId: string | null;
  categoryId: string | null;
  state: ArticleState;
}

export function fetchArticles(query: ArticleListQuery, signal: AbortSignal) {
  return apiRequest('/articles', { schema: pageOf(articleListItemSchema), query: { ...query }, signal });
}

export function fetchArticle(id: string, signal: AbortSignal) {
  return apiRequest(`/articles/${encodeURIComponent(id)}`, { schema: articleSchema, signal });
}

export function fetchArticleSuggestions(subject: string, signal: AbortSignal) {
  return apiRequest('/articles/suggestions', {
    schema: articleSuggestionsSchema,
    query: { subject },
    signal,
  });
}

export function fetchArticleAbilities(signal: AbortSignal) {
  return apiRequest('/articles/abilities', { schema: articleAbilitiesSchema, signal });
}

export function postArticle(body: ArticleBody) {
  return apiRequest('/articles', { method: 'POST', schema: articleSchema, body });
}

export function putArticle(id: string, body: ArticleBody & { version: number }) {
  return apiRequest(`/articles/${id}`, { method: 'PUT', schema: articleSchema, body });
}

export function deleteArticle(id: string, version: number) {
  return apiRequest(`/articles/${id}`, { method: 'DELETE', schema: noContent, query: { version } });
}
