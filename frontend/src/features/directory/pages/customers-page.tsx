import { useQuery } from '@tanstack/react-query';
import { ActiveBadge } from '@/components/active-badge';
import { Avatar } from '@/components/avatar';
import { dataTableColumns } from '@/components/data-table/features';
import { ManagedPage } from '@/components/managed/managed-page';
import { isText, only, useManagedList } from '@/components/managed/use-managed-list';
import { SearchBox } from '@/components/search-box';
import { Timestamp } from '@/components/timestamp';
import { NumberLink } from '@/features/tickets/components/number-link';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { directoryQueries } from '../queries/directory.options';
import type { Customer } from '../schemas/directory.schemas';

const helper = dataTableColumns<Customer>();

const columns = helper.columns([
  helper.accessor('displayName', {
    id: 'name',
    header: 'Name',
    meta: { label: 'Name' },
    cell: ({ row: { original: person }, table }) => {
      const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

      return (
        <span className="flex items-start gap-2.5">
          <Avatar name={person.displayName} className="mt-0.5" />
          <span className="min-w-0">
            <span className="block truncate font-medium">{person.displayName}</span>
            <span className="block truncate text-xs text-muted-foreground">{person.email}</span>
            {!person.isActive && (
              <span className="mt-1 block">
                <ActiveBadge isActive={false} />
              </span>
            )}
            {isHere('openTickets') && (
              <span className="mt-1 block text-xs">
                <OpenTickets person={person} /> open of <AllTickets person={person} />, last{' '}
                <Timestamp value={person.lastRequestAt} />
              </span>
            )}
          </span>
        </span>
      );
    },
  }),
  helper.accessor('openTickets', {
    header: 'Open tickets',
    meta: { label: 'Open tickets', from: 672, align: 'end' },
    size: 130,
    sortDescFirst: true,
    cell: ({ row: { original } }) => <OpenTickets person={original} />,
  }),
  helper.accessor('tickets', {
    header: 'All tickets',
    meta: { label: 'All tickets', from: 672, align: 'end' },
    size: 120,
    sortDescFirst: true,
    cell: ({ row: { original } }) => <AllTickets person={original} />,
  }),
  helper.accessor('lastRequestAt', {
    header: 'Last request',
    meta: { label: 'Last request', from: 672 },
    size: 160,
    sortDescFirst: true,
    cell: ({ getValue }) => <Timestamp value={getValue()} className="text-muted-foreground" />,
  }),
]);

function OpenTickets({ person }: { person: Customer }) {
  return (
    <NumberLink
      value={person.openTickets}
      label={`open tickets of ${person.displayName}`}
      search={{ requester: person.id, status: unfinishedStatuses }}
    />
  );
}

function AllTickets({ person }: { person: Customer }) {
  return (
    <NumberLink
      value={person.tickets}
      label={`tickets of ${person.displayName}`}
      search={{ requester: person.id }}
    />
  );
}

export function CustomersPage() {
  const [list, changeList, filters] = useManagedList(
    ['-lastRequestAt', 'name', 'email', 'openTickets', 'tickets'],
    { search: isText },
  );
  const [search] = filters.search;

  return (
    <ManagedPage
      title="Requesters"
      description="Everybody who has asked your departments for something. The numbers count the tickets that you can see."
      tableId="customers"
      columns={columns}
      query={useQuery(directoryQueries.customers({ ...list, search }))}
      list={list}
      onListChange={changeList}
      isFiltered={search !== undefined}
      toolbar={
        <SearchBox
          value={search ?? ''}
          label="Search requesters"
          placeholder="Name or email"
          onSearch={(text) => {
            changeList({}, { search: only(text) }, { replace: true });
          }}
        />
      }
      emptyTitle="Nobody has asked for anything yet"
      emptyText="People appear here with their first ticket to one of your departments."
    />
  );
}
