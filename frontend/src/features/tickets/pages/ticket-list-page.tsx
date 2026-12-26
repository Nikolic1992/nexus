import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { PlusIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import { NativeSelect } from '@/components/ui/native-select';
import { Skeleton } from '@/components/ui/skeleton';
import { useCurrentUser } from '@/features/auth/current-user';
import { Notice } from '../components/notice';
import { Pagination } from '../components/pagination';
import { TicketFilters } from '../components/ticket-filters';
import { TicketTable } from '../components/ticket-table';
import { hasFilters, toApiQuery, type View } from '../list-search';
import { ticketQueries } from '../queries/ticket.options';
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
  { value: 'status', label: 'Status' },
];

export function TicketListPage() {
  const { permissions } = useCurrentUser();
  const isStaff = permissions.includes('tickets.update');
  const [search, change] = useListSearch();
  const { data, error, isFetching, isPlaceholderData, refetch } = useQuery(
    ticketQueries.list(toApiQuery(search)),
  );

  return (
    <Page
      title="Tickets"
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
                change({ view, ...(view === 'mine' || view === 'unassigned' ? { assignee: [] } : {}) });
              }}
            >
              {label}
            </button>
          ))}
        </div>
      </div>
      <TicketFilters search={search} onChange={change} />
      {/* Columns depend on the room the list has, which the sidebar changes as much as the window does. */}
      <div className="@container">
        <NativeSelect
          aria-label="Sort by"
          className="mt-2 @2xl:hidden"
          value={search.sort}
          onChange={(event) => {
            change({ sort: event.target.value });
          }}
        >
          {!sortChoices.some(({ value }) => value === search.sort) && (
            <option value={search.sort}>Custom order</option>
          )}
          {sortChoices.map(({ value, label }) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </NativeSelect>

        <div className="mt-4">
          {error ? (
            <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
          ) : !data ? (
            <ListSkeleton />
          ) : data.items.length === 0 ? (
            <Empty>
              {data.totalCount > 0 ? (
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
                  <p className="mt-1 text-muted-foreground">
                    Remove a filter or search for something shorter.
                  </p>
                </>
              ) : (
                <EmptyView view={search.view} isStaff={isStaff} />
              )}
            </Empty>
          ) : (
            <div
              aria-busy={isPlaceholderData}
              className={cn(
                'rounded-lg border bg-card transition-opacity',
                isPlaceholderData && 'opacity-60',
              )}
            >
              <TicketTable
                tickets={data.items}
                sort={search.sort}
                onSortChange={(sort) => {
                  change({ sort });
                }}
                hideRequester={!isStaff}
              />
              <Pagination
                page={data.page}
                pageSize={data.pageSize}
                totalCount={data.totalCount}
                onPageChange={(page) => {
                  change({ page });
                }}
                onPageSizeChange={(pageSize) => {
                  change({ pageSize });
                }}
              />
            </div>
          )}
        </div>
      </div>
    </Page>
  );
}

function Empty({ children }: { children: ReactNode }) {
  return (
    <div role="status" className="rounded-lg border border-dashed px-6 py-14 text-center">
      {children}
    </div>
  );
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

function ListSkeleton() {
  return (
    <div role="status" className="divide-y rounded-lg border bg-card">
      <span className="sr-only">Loading tickets</span>
      {Array.from({ length: 8 }, (_, index) => (
        <div key={index} className="flex items-center gap-6 px-3 py-3">
          <div className="flex-1 space-y-2">
            <Skeleton className="h-4 w-2/3" />
            <Skeleton className="h-3 w-24" />
          </div>
          <Skeleton className="hidden h-5 w-24 md:block" />
          <Skeleton className="hidden h-4 w-20 md:block" />
          <Skeleton className="hidden h-4 w-32 md:block" />
        </div>
      ))}
    </div>
  );
}
