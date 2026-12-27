import { useMutation, useQuery } from '@tanstack/react-query';
import { PlusIcon } from 'lucide-react';
import { Link } from 'react-router';
import { ColumnMenu } from '@/components/data-table/column-menu';
import { DataTable } from '@/components/data-table/data-table';
import { Pagination } from '@/components/data-table/pagination';
import { SelectionBar } from '@/components/data-table/selection-bar';
import { useDataTable } from '@/components/data-table/use-data-table';
import { useRowSelection } from '@/components/data-table/use-row-selection';
import { FormError } from '@/components/form/form-error';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import { NativeSelect } from '@/components/ui/native-select';
import { useCurrentUser } from '@/features/auth/current-user';
import { BulkActions } from '../components/bulk-actions';
import { ExportMenu } from '../components/export-menu';
import { Notice } from '../components/notice';
import { SavedViewsMenu } from '../components/saved-views-menu';
import { ticketColumns } from '../components/ticket-columns';
import { TicketFilters } from '../components/ticket-filters';
import { criteriaKey, hasFilters, toApiQuery, toCriteria, type View } from '../list-search';
import { exportTicketsOptions } from '../mutations/ticket.mutations';
import { ticketQueries } from '../queries/ticket.options';
import type { TicketListItem } from '../schemas/ticket.schemas';
import { useListSearch } from '../use-list-search';

const staffViews: { view: View; label: string }[] = [
  { view: 'all', label: 'All tickets' },
  { view: 'mine', label: 'Assigned to me' },
  { view: 'unassigned', label: 'Unassigned' },
  { view: 'watching', label: 'Watching' },
  { view: 'requested', label: 'My requests' },
];
const requesterViews: { view: View; label: string }[] = [
  { view: 'all', label: 'My tickets' },
  { view: 'watching', label: 'Watching' },
];

/** For small screens, where the table has no headings to sort by. */
const sortChoices = [
  { value: '-updatedAt', label: 'Last updated' },
  { value: '-createdAt', label: 'Newest first' },
  { value: 'createdAt', label: 'Oldest first' },
  { value: '-priority', label: 'Highest priority' },
  { value: 'dueAt', label: 'Due soonest' },
  { value: 'slaDueAt', label: 'SLA deadline' },
  { value: 'status', label: 'Status' },
];

const TABLE = 'tickets';

export function TicketListPage() {
  const { permissions } = useCurrentUser();
  const isStaff = permissions.includes('tickets.update');
  const [search, change] = useListSearch();
  const criteria = toCriteria(search);
  const query = useQuery(ticketQueries.list(toApiQuery(search)));
  const exporting = useMutation(exportTicketsOptions());
  const tickets = query.data?.items ?? noTickets;
  const totalCount = query.data?.totalCount ?? 0;

  const selection = useRowSelection({
    // Pages and the order leave the same tickets on the list. Other filters do not.
    scope: criteriaKey(criteria),
    pageRows: tickets,
    totalCount,
    getRowId,
  });
  const model = useDataTable({
    id: TABLE,
    columns: ticketColumns,
    rows: tickets,
    getRowId,
    // On their own tickets they are the requester, every time, and deadlines are for those who work on them.
    without: isStaff ? undefined : requesterHides,
    sort: search.sort,
    onSortChange: (sort) => {
      change({ sort });
    },
    selection,
  });

  function exportTickets(rows: readonly TicketListItem[] | 'all') {
    exporting.mutate(
      rows === 'all'
        ? { filter: criteria, sort: search.sort }
        : { ids: rows.map(getRowId), sort: search.sort },
    );
  }

  return (
    <Page
      title={!isStaff ? 'My tickets' : search.view === 'mine' ? 'My work' : 'Tickets'}
      wide
      actions={
        permissions.includes('tickets.create') && (
          <Button asChild size="sm">
            <Link to="/tickets/new">
              <PlusIcon aria-hidden />
              New ticket
            </Link>
          </Button>
        )
      }
    >
      <Notice />
      <div className="mb-3 border-b">
        <div
          role="group"
          aria-label="Views"
          className="-mb-px flex [scrollbar-width:none] gap-4 overflow-x-auto"
        >
          {(isStaff ? staffViews : requesterViews).map(({ view, label }) => (
            <button
              key={view}
              type="button"
              aria-pressed={search.view === view}
              className="h-9 border-b-2 border-transparent text-sm whitespace-nowrap text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset aria-pressed:border-primary aria-pressed:font-medium aria-pressed:text-foreground"
              onClick={() => {
                // These views decide about the assignee themselves.
                change({
                  view,
                  saved: '',
                  ...(view === 'mine' || view === 'unassigned' ? { assignee: [] } : {}),
                });
              }}
            >
              {label}
            </button>
          ))}
        </div>
      </div>
      <TicketFilters search={search} onChange={change} />
      <div role="group" aria-label="List" className="mt-2 flex flex-wrap items-center gap-2">
        {/* A phone shows one heading only, so the order is chosen here. */}
        {model.isCompact && (
          <NativeSelect
            aria-label="Sort by"
            className="min-w-34 flex-1"
            value={search.sort}
            onChange={(event) => {
              change({ sort: event.target.value });
            }}
          >
            {!sortChoices.some(({ value }) => value === search.sort) && (
              <option value={search.sort}>Custom order</option>
            )}
            {sortChoices
              .filter(({ value }) => isStaff || value !== 'slaDueAt')
              .map(({ value, label }) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
          </NativeSelect>
        )}
        <div className="ml-auto flex flex-wrap items-center justify-end gap-2">
          <SavedViewsMenu search={search} onChange={change} />
          <ColumnMenu model={model} />
          <ExportMenu
            pageCount={tickets.length}
            totalCount={totalCount}
            isExporting={exporting.isPending}
            onExportPage={() => {
              exportTickets(tickets);
            }}
            onExportAll={() => {
              exportTickets('all');
            }}
          />
        </div>
      </div>
      {exporting.error && (
        <div className="mt-2">
          <FormError error={exporting.error} />
        </div>
      )}

      <div className="mt-3">
        <DataTable
          model={model}
          label="Tickets"
          query={query}
          loadingLabel="Loading tickets"
          rowLabel={({ number }) => number}
          empty={
            totalCount > 0 ? (
              <>
                <h2 className="font-medium">This page is empty</h2>
                <p className="mt-1 text-muted-foreground">
                  The list has become shorter since this address was opened.
                </p>
                <Button
                  variant="outline"
                  size="sm"
                  className="mt-4"
                  onClick={() => {
                    change({ page: 1 });
                  }}
                >
                  Go to the first page
                </Button>
              </>
            ) : hasFilters(search) ? (
              <>
                <h2 className="font-medium">No ticket matches</h2>
                <p className="mt-1 text-muted-foreground">Remove a filter or search for something shorter.</p>
              </>
            ) : (
              <EmptyView view={search.view} isStaff={isStaff} />
            )
          }
          pagination={
            query.data && (
              <Pagination
                page={query.data.page}
                pageSize={query.data.pageSize}
                totalCount={totalCount}
                onPageChange={(page) => {
                  change({ page });
                }}
                onPageSizeChange={(pageSize) => {
                  change({ pageSize });
                }}
              />
            )
          }
          selectionBar={
            <SelectionBar
              tableId={TABLE}
              selection={selection}
              pageCount={tickets.length}
              totalCount={totalCount}
            >
              <BulkActions
                tableId={TABLE}
                selection={selection}
                criteria={criteria}
                isExporting={exporting.isPending}
                onExport={() => {
                  exportTickets(selection.isAll ? 'all' : selection.rows);
                }}
              />
            </SelectionBar>
          }
        />
      </div>
    </Page>
  );
}

const noTickets: readonly TicketListItem[] = [];
const requesterHides = ['requester', 'slaDueAt'];

function getRowId({ id }: TicketListItem) {
  return id;
}

function EmptyView({ view, isStaff }: { view: View; isStaff: boolean }) {
  const [title, detail] = {
    all: isStaff
      ? [
          'No tickets yet',
          'You see the tickets of the departments whose teams you belong to. An administrator can add you to a team.',
        ]
      : ['You have no tickets yet', 'Open one when you need help. You can follow its progress here.'],
    mine: ['Nothing is assigned to you', 'Pick up a ticket from the unassigned ones.'],
    unassigned: ['Every ticket has an owner', 'New requests appear here until somebody takes them.'],
    watching: ['You are not watching any ticket', 'Choose Watch on a ticket to keep an eye on it here.'],
    requested: ['You have not asked for anything', 'Tickets you open for yourself appear here.'],
  }[view];

  return (
    <>
      <h2 className="font-medium">{title}</h2>
      <p className="mx-auto mt-1 max-w-md text-muted-foreground">{detail}</p>
    </>
  );
}
