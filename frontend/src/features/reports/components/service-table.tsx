import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { DataTable } from '@/components/data-table/data-table';
import { dataTableColumns } from '@/components/data-table/features';
import { Pagination } from '@/components/data-table/pagination';
import { useDataTable } from '@/components/data-table/use-data-table';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import type { Period } from '@/features/dashboard/period';
import type { SlaCount } from '@/features/dashboard/schemas/dashboard.schemas';
import { complianceOf } from '@/features/dashboard/sla-share';
import { NumberLink } from '@/features/tickets/components/number-link';
import type { ListSearch } from '@/features/tickets/list-search';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { formatDuration } from '@/lib/format';
import type { Grouping } from '../api/reports.api';
import { reportQueries } from '../queries/report.options';
import type { ServiceReport, ServiceRow } from '../schemas/report.schemas';

export interface ReportTableProps {
  period: Period;
  list: ManagedListQuery;
  onListChange: (changes: Partial<ManagedListQuery>) => void;
}

const titles: Record<Grouping, { heading: string; missing: string }> = {
  Department: { heading: 'Department', missing: 'No department' },
  Team: { heading: 'Team', missing: 'No team' },
  Category: { heading: 'Category', missing: 'No category' },
};

const filterOf = { Department: 'departmentId', Team: 'teamId', Category: 'categoryId' } as const;

/** A row together with what its numbers link to. */
type Row = ServiceRow & { days: ServiceReport['period'] };

const helper = dataTableColumns<Row>();

const columnsFor = (groupBy: Grouping) => {
  const { heading, missing } = titles[groupBy];
  const nameOf = ({ group }: Row) => group?.name ?? missing;
  const searchFor = ({ group }: Row, filter: Partial<ListSearch>): Partial<ListSearch> | undefined => {
    // The ticket list can show those without a team, but has no filter for those without a category.
    if (!group && groupBy !== 'Team') return undefined;
    return { ...filter, [filterOf[groupBy]]: [group?.id ?? 'none'] };
  };

  return helper.columns([
    helper.accessor(nameOf, {
      id: 'name',
      header: heading,
      meta: { label: heading },
      cell: ({ row: { original: row }, table }) => (
        <>
          <span className="block truncate font-medium">{nameOf(row)}</span>
          {row.department && (
            <span className="block truncate text-xs text-muted-foreground">{row.department}</span>
          )}
          {table.options.meta?.crowdedOut.has('resolved') && (
            <span className="mt-1 block text-xs">
              {row.created} created, {row.resolved} resolved, {row.open} open
              <span className="block text-muted-foreground">
                SLA: {complianceOf(row.firstResponse)} of responses, {complianceOf(row.resolution)} of
                resolutions in time
              </span>
            </span>
          )}
        </>
      ),
    }),
    helper.accessor('created', {
      header: 'Created',
      meta: { label: 'Created', from: 672, align: 'end' },
      size: 100,
      sortDescFirst: true,
      cell: ({ row: { original: row } }) => (
        <NumberLink
          value={row.created}
          label={`created, ${nameOf(row)}`}
          search={searchFor(row, { createdFrom: row.days.from, createdTo: row.days.to })}
        />
      ),
    }),
    helper.accessor('resolved', {
      header: 'Resolved',
      meta: { label: 'Resolved', from: 672, align: 'end' },
      size: 100,
      sortDescFirst: true,
      cell: ({ row: { original: row } }) => (
        <NumberLink
          value={row.resolved}
          label={`resolved, ${nameOf(row)}`}
          search={searchFor(row, { resolvedFrom: row.days.from, resolvedTo: row.days.to })}
        />
      ),
    }),
    helper.accessor('averageResolutionMinutes', {
      id: 'averageResolution',
      header: 'Average time',
      meta: { label: 'Average time to resolve', from: 900, align: 'end' },
      size: 130,
      sortDescFirst: true,
      cell: ({ getValue }) => <Duration minutes={getValue()} />,
    }),
    helper.accessor('firstResponse', {
      header: 'Response in time',
      meta: { label: 'Response in time', from: 800, align: 'end' },
      size: 150,
      cell: ({ getValue }) => <Share count={getValue()} />,
    }),
    helper.accessor('resolution', {
      header: 'Resolution in time',
      meta: { label: 'Resolution in time', from: 800, align: 'end' },
      size: 160,
      cell: ({ getValue }) => <Share count={getValue()} />,
    }),
    helper.accessor('open', {
      header: 'Open now',
      meta: { label: 'Open now', from: 672, align: 'end' },
      size: 110,
      sortDescFirst: true,
      cell: ({ row: { original: row } }) => (
        <NumberLink
          value={row.open}
          label={`open, ${nameOf(row)}`}
          search={searchFor(row, { status: unfinishedStatuses })}
        />
      ),
    }),
  ]);
};

export function Duration({ minutes }: { minutes: number | null }) {
  return minutes === null ? (
    <span className="text-muted-foreground">–</span>
  ) : (
    <span className="whitespace-nowrap">{formatDuration(minutes)}</span>
  );
}

function Share({ count }: { count: SlaCount }) {
  const total = count.met + count.missed;
  if (total === 0) return <span className="text-muted-foreground">–</span>;

  return (
    <>
      {complianceOf(count)}{' '}
      <span className="text-xs text-muted-foreground">
        {count.met} of {total}
      </span>
    </>
  );
}

const none: Row[] = [];

export function ServiceTable({
  period,
  groupBy,
  list,
  onListChange,
}: ReportTableProps & { groupBy: Grouping }) {
  const query = useQuery({
    ...reportQueries.service(period, groupBy, list),
    // Rows of departments under the heading "Team" would be wrong, even for a moment.
    placeholderData: (previous, previousQuery) =>
      previousQuery?.queryKey[3] === groupBy ? previous : undefined,
  });
  const { data } = query;
  const [columns] = useState(() => columnsFor(groupBy));
  const model = useDataTable({
    id: `report-${groupBy.toLowerCase()}`,
    columns,
    rows: data?.rows.items.map((row) => ({ ...row, days: data.period })) ?? none,
    getRowId: ({ group }) => group?.id ?? 'none',
    sort: list.sort,
    onSortChange: (sort) => {
      onListChange({ sort });
    },
  });

  return (
    <>
      {data && data.rows.totalCount > 0 && <Totals totals={data.totals} />}
      <DataTable
        model={model}
        label={`Comparison by ${groupBy.toLowerCase()}`}
        query={query}
        loadingLabel="Loading the comparison"
        empty={
          <p className="text-muted-foreground">There were no tickets in this period, and none is open.</p>
        }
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
    </>
  );
}

/** Of every row, also of those on other pages. */
function Totals({ totals }: { totals: ServiceRow }) {
  const figures = [
    ['Created', totals.created.toLocaleString('en-GB')],
    ['Resolved', totals.resolved.toLocaleString('en-GB')],
    [
      'Average time',
      totals.averageResolutionMinutes === null ? '–' : formatDuration(totals.averageResolutionMinutes),
    ],
    ['Response in time', complianceOf(totals.firstResponse)],
    ['Resolution in time', complianceOf(totals.resolution)],
    ['Open now', totals.open.toLocaleString('en-GB')],
  ] as const;

  return (
    <dl
      aria-label="All together"
      className="mb-3 grid grid-cols-2 gap-x-6 gap-y-3 rounded-lg border bg-card px-4 py-3 @lg:@max-4xl:grid-cols-3 @4xl:grid-cols-6"
    >
      {figures.map(([label, value]) => (
        <div key={label}>
          <dt className="text-xs text-muted-foreground">{label}</dt>
          <dd className="text-lg font-semibold tabular-nums">{value}</dd>
        </div>
      ))}
    </dl>
  );
}
