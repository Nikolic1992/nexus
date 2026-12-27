import { useQuery } from '@tanstack/react-query';
import { PencilIcon } from 'lucide-react';
import { Link, useParams } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { Page } from '@/components/layout/page';
import { Timestamp } from '@/components/timestamp';
import { Button } from '@/components/ui/button';
import { useCurrentUser } from '@/features/auth/current-user';
import { Notice } from '@/features/tickets/components/notice';
import { WHOLE_ORGANISATION } from '../components/article-columns';
import { ArticleMissing } from '../components/article-missing';
import { ArticleSkeleton } from '../components/article-skeleton';
import { ArticleStateBadge } from '../components/article-state-badge';
import { Markdown } from '../components/markdown';
import { isMissing } from '../is-missing';
import { articleQueries } from '../queries/article.options';

export function ArticlePage() {
  const { articleId = '' } = useParams();
  const { data: article, error, isFetching, refetch } = useQuery(articleQueries.article(articleId));
  const mayAsk = useCurrentUser().permissions.includes('tickets.create');

  if (isMissing(error)) return <ArticleMissing />;

  if (!article) {
    return error ? (
      <Page title="Article">
        <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
      </Page>
    ) : (
      <ArticleSkeleton />
    );
  }

  return (
    <Page
      title={article.title}
      actions={
        article.mayChange && (
          <Button asChild variant="outline" size="sm">
            <Link to={`/knowledge/${article.id}/edit`}>
              <PencilIcon aria-hidden />
              Edit
            </Link>
          </Button>
        )
      }
    >
      <Notice />
      <p className="-mt-3 mb-6 flex flex-wrap items-center gap-x-2 gap-y-1 border-b pb-4 text-sm text-muted-foreground">
        {article.state === 'Draft' && <ArticleStateBadge state="Draft" />}
        <span>
          {article.department?.name ?? WHOLE_ORGANISATION}
          {article.category && ` · ${article.category.name}`} · by {article.author.displayName} · updated{' '}
          <Timestamp value={article.updatedAt} />
        </span>
      </p>
      <article className="max-w-prose">
        <Markdown>{article.body}</Markdown>
      </article>
      {mayAsk && (
        <p className="mt-10 max-w-prose border-t pt-4 text-sm text-muted-foreground">
          Did this not help?{' '}
          <Link
            to="/tickets/new"
            className="rounded-sm text-primary underline underline-offset-4 outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            Open a ticket
          </Link>
        </p>
      )}
    </Page>
  );
}
