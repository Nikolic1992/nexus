import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import type { Save } from '@/components/managed/use-versioned-save';
import { type ArticleBody, deleteArticle, postArticle, putArticle } from '../api/articles.api';
import { articleKeys } from '../queries/article.keys';

export function saveArticleOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<ArticleBody>) =>
      base ? putArticle(base.id, { ...body, version: base.version }) : postArticle(body),
    onSuccess: (article) => {
      // The page of the article comes next, and shows this at once.
      queryClient.setQueryData(articleKeys.item(article.id), article);
      void queryClient.invalidateQueries({ queryKey: articleKeys.all });
    },
  });
}

export function deleteArticleOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ id, version }: { id: string; version: number }) => deleteArticle(id, version),
    onSuccess: (_, { id }) => {
      // Its editor is still open for a moment, and must not ask for what is gone.
      void queryClient.invalidateQueries({
        queryKey: articleKeys.all,
        predicate: ({ queryKey }) => !queryKey.includes(id),
      });
    },
  });
}
