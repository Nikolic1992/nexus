import { Link } from 'react-router';
import { dataTableColumns } from '@/components/data-table/features';
import { Timestamp } from '@/components/timestamp';
import type { ArticleListItem } from '../schemas/article.schemas';
import { ArticleStateBadge } from './article-state-badge';

const helper = dataTableColumns<ArticleListItem>();

export const WHOLE_ORGANISATION = 'Whole organisation';

/** Readers find published articles only, so the state would tell them nothing. */
export const articleColumnsFor = (withState: boolean) =>
  helper.columns([
    helper.accessor('title', {
      header: 'Title',
      meta: { label: 'Title' },
      cell: ({ row: { original: article }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <>
            {/* The link covers the whole row, which stays one stop for the keyboard. */}
            <Link
              to={`/knowledge/${article.id}`}
              className="line-clamp-2 font-medium outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset md:block md:truncate"
            >
              {article.title}
            </Link>
            {isHere('department') && (
              <span className="block truncate text-xs text-muted-foreground">
                {article.department?.name ?? WHOLE_ORGANISATION}
                {article.category && ` · ${article.category.name}`}
              </span>
            )}
            {isHere('state') && article.state === 'Draft' && (
              <span className="mt-1.5 block">
                <ArticleStateBadge state="Draft" />
              </span>
            )}
          </>
        );
      },
    }),
    helper.display({
      id: 'department',
      header: 'Department',
      meta: { label: 'Department', from: 672 },
      size: 200,
      cell: ({ row: { original } }) => (
        <span className="block truncate">{original.department?.name ?? WHOLE_ORGANISATION}</span>
      ),
    }),
    helper.display({
      id: 'category',
      header: 'Category',
      meta: { label: 'Category', from: 900 },
      size: 190,
      cell: ({ row: { original } }) => (
        <span className="block truncate text-muted-foreground">{original.category?.name}</span>
      ),
    }),
    ...(withState
      ? [
          helper.accessor('state', {
            header: 'State',
            meta: { label: 'State', from: 672 },
            size: 130,
            cell: ({ getValue }) => <ArticleStateBadge state={getValue()} />,
          }),
        ]
      : []),
    helper.accessor('updatedAt', {
      header: 'Updated',
      meta: { label: 'Updated', from: 672 },
      size: 150,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);
