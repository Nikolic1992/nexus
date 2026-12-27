import { useQuery } from '@tanstack/react-query';
import { Avatar } from '@/components/avatar';
import { DataTable } from '@/components/data-table/data-table';
import { dataTableColumns } from '@/components/data-table/features';
import { Pagination } from '@/components/data-table/pagination';
import { useDataTable } from '@/components/data-table/use-data-table';
import { formatDuration } from '@/lib/format';
import { reportQueries } from '../queries/report.options';
import type { AgentRow } from '../schemas/report.schemas';
import { Duration, type ReportTableProps } from './service-table';

const helper = dataTableColumns<AgentRow>();

const columns = helper.columns([
  helper.accessor((row) => row.agent.displayName, {
    id: 'name',
    header: 'Agent',
    meta: { label: 'Agent' },
    cell: ({ row: { original: row }, table }) => (
      <span className="flex items-center gap-2.5">
        <Avatar name={row.agent.displayName} />
        <span className="min-w-0">
          <span className="block truncate font-medium">{row.agent.displayName}</span>
          {table.options.meta?.crowdedOut.has('resolved') && (
            <span className="block text-xs text-muted-foreground">
              {row.resolved} resolved
              {row.averageResolutionMinutes !== null &&
                ` in ${formatDuration(row.averageResolutionMinutes)} on average`}
              , {row.open} open
            </span>
          )}
        </span>
      </span>
    ),
  }),
  helper.accessor('resolved', {
    header: 'Resolved',
    meta: { label: 'Resolved', from: 672, align: 'end' },
    size: 130,
    sortDescFirst: true,
    cell: ({ getValue }) => getValue().toLocaleString('en-GB'),
  }),
  helper.accessor('averageResolutionMinutes', {
    id: 'averageResolution',
    header: 'Average time',
    meta: { label: 'Average time to resolve', from: 672, align: 'end' },
    size: 160,
    sortDescFirst: true,
    cell: ({ getValue }) => <Duration minutes={getValue()} />,
  }),
  helper.accessor('open', {
    header: 'Open now',
    meta: { label: 'Open now', from: 672, align: 'end' },
    size: 130,
    sortDescFirst: true,
    cell: ({ getValue }) => getValue().toLocaleString('en-GB'),
  }),
]);

const none: AgentRow[] = [];

/** Credits whoever owned a ticket when it was resolved, as the dashboard does. */
export function AgentTable({ period, list, onListChange }: ReportTableProps) {
  const query = useQuery(reportQueries.agents(period, list));
  const { data } = query;
  const model = useDataTable({
    id: 'report-agents',
    columns,
    rows: data?.rows.items ?? none,
    getRowId: ({ agent }) => agent.id,
    sort: list.sort,
    onSortChange: (sort) => {
      onListChange({ sort });
    },
  });

  return (
    <DataTable
      model={model}
      label="Comparison by agent"
      query={query}
      loadingLabel="Loading the comparison"
      empty={<p className="text-muted-foreground">Nobody owned or resolved a ticket in this period.</p>}
      pagination={
        data && (
          <Pagination
            page={data.rows.page}
            pageSize={data.rows.pageSize}
            totalCount={data.rows.totalCount}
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
  );
}
