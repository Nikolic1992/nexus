import { useQuery } from '@tanstack/react-query';
import { useParams } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { Page } from '@/components/layout/page';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { ArticleEditor } from '../components/article-editor';
import { ArticleMissing } from '../components/article-missing';
import { ArticleSkeleton } from '../components/article-skeleton';
import { isMissing } from '../is-missing';
import { articleQueries } from '../queries/article.options';

/** Writes a new article, or changes the one in the address. */
export function ArticleEditorPage() {
  const { articleId } = useParams();
  const article = useQuery({ ...articleQueries.article(articleId ?? ''), enabled: articleId !== undefined });
  const abilities = useQuery(articleQueries.abilities());
  const departments = useQuery(directoryQueries.departments());
  const title = articleId ? 'Edit article' : 'New article';

  if (isMissing(article.error)) return <ArticleMissing />;

  const failed = [article, abilities, departments].find(({ error, data }) => error && !data);
  if (failed) {
    return (
      <Page title={title}>
        <ErrorState
          error={failed.error}
          onRetry={() => void failed.refetch()}
          isRetrying={failed.isFetching}
        />
      </Page>
    );
  }
  if (!abilities.data || !departments.data || (articleId && !article.data)) return <ArticleSkeleton />;

  if (article.data ? !article.data.mayChange : !abilities.data.write) {
    return (
      <Page title={title}>
        <p className="text-muted-foreground">
          You write articles for the departments that you work in.{' '}
          {article.data
            ? 'This one belongs to others.'
            : 'You are in none of their teams at present. An administrator can add you to one.'}
        </p>
      </Page>
    );
  }

  return (
    <Page
      title={title}
      wide
      description="Answer one question. Everybody who is signed in can read what is published."
    >
      <ArticleEditor
        key={articleId ?? 'new'}
        article={article.data}
        departments={departments.data.filter(({ worksHere }) => worksHere)}
        isForEverybody={abilities.data.writeForEverybody}
      />
    </Page>
  );
}
