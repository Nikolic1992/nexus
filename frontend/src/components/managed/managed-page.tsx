import type { UseQueryResult } from '@tanstack/react-query';
import type { RowData } from '@tanstack/react-table';
import { PlusIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { ColumnMenu } from '@/components/data-table/column-menu';
import { DataTable } from '@/components/data-table/data-table';
import type { DataTableColumns } from '@/components/data-table/features';
import { Pagination } from '@/components/data-table/pagination';
import { useDataTable } from '@/components/data-table/use-data-table';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import type { ManagedListQuery } from './use-managed-list';

interface ManagedPageProps<TRow extends RowData & { id: string }> {
  title: string;
  description: string;
  /** Left out for lists that nobody adds to, or not this reader. */
  creation?: { label: string; onCreate: () => void };
  /** Other buttons beside the title. */
  actions?: ReactNode;
  /** Filters above the table. */
  toolbar?: ReactNode;
  /** True when a filter hides something, so that an empty list says so. */
  isFiltered?: boolean;
  /** Names the table among the stored preferences. */
  tableId: string;
  columns: DataTableColumns<TRow>;
  query: UseQueryResult<{ items: TRow[]; page: number; pageSize: number; totalCount: number }>;
  list: ManagedListQuery;
  onListChange: (changes: Partial<ManagedListQuery>) => void;
  emptyTitle: string;
  emptyText: string;
  /** Dialogs. */
  children?: ReactNode;
}

const none: never[] = [];

/** The lists that administrators keep: what is in them differs, how they work does not. */
export function ManagedPage<TRow extends RowData & { id: string }>({
  title,
  description,
  creation,
  actions,
  toolbar,
  isFiltered = false,
  tableId,
  columns,
  query,
  list,
  onListChange,
  emptyTitle,
  emptyText,
  children,
}: ManagedPageProps<TRow>) {
  const model = useDataTable<TRow>({
    id: tableId,
    columns,
    rows: query.data?.items ?? none,
    getRowId: ({ id }) => id,
    sort: list.sort || undefined,
    onSortChange: list.sort
      ? (sort) => {
          onListChange({ sort });
        }
      : undefined,
  });
  const isBeyondTheEnd = (query.data?.totalCount ?? 0) > 0;

  return (
    <Page
      title={title}
      wide
      description={description}
      actions={
        <>
          <ColumnMenu model={model} />
          {actions}
          {creation && (
            <Button size="sm" onClick={creation.onCreate}>
              <PlusIcon aria-hidden />
              {creation.label}
            </Button>
          )}
        </>
      }
    >
      {toolbar && <div className="mb-3 flex flex-wrap items-center gap-2">{toolbar}</div>}
      <DataTable
        model={model}
        label={title}
        query={query}
        loadingLabel={`Loading ${title.toLowerCase()}`}
        empty={
          <>
            <h2 className="font-medium">
              {isBeyondTheEnd ? 'This page is empty' : isFiltered ? 'Nothing matches' : emptyTitle}
            </h2>
            <p className="mx-auto mt-1 max-w-md text-muted-foreground">
              {isBeyondTheEnd
                ? 'The list has become shorter since this address was opened.'
                : isFiltered
                  ? 'Remove a filter or search for something shorter.'
                  : emptyText}
            </p>
            {isBeyondTheEnd && (
              <Button
                variant="outline"
                size="sm"
                className="mt-4"
                onClick={() => {
                  onListChange({ page: 1 });
                }}
              >
                Go to the first page
              </Button>
            )}
          </>
        }
        pagination={
          query.data && (
            <Pagination
              page={query.data.page}
              pageSize={query.data.pageSize}
              totalCount={query.data.totalCount}
              onPageChange={(page) => {
                onListChange({ page });
              }}
              onPageSizeChange={(pageSize) => {
                onListChange({ pageSize });
              }}
            />
          )
        }
      />
      {children}
    </Page>
  );
}
