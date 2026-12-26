import {
  createColumnHelper,
  rowSortingFeature,
  type SortingState,
  tableFeatures,
  useTable,
} from '@tanstack/react-table';
import { cn } from 'cn';
import { ArrowDownIcon, ArrowUpIcon } from 'lucide-react';
import { Link } from 'react-router';
import { Avatar } from '@/components/avatar';
import { Timestamp } from '@/components/timestamp';
import type { TicketListItem } from '../schemas/ticket.schemas';
import { DueDate, PriorityMark, TicketStatusBadge } from './ticket-badges';

const features = tableFeatures({ rowSortingFeature });
const helper = createColumnHelper<typeof features, TicketListItem>();

// The identifiers are the sort fields of the API. All sorting happens there.
const columns = helper.columns([
  helper.accessor('subject', { header: 'Ticket', cell: ({ row }) => <SubjectCell ticket={row.original} /> }),
  helper.accessor('status', {
    header: 'Status',
    cell: ({ getValue }) => <TicketStatusBadge status={getValue()} />,
  }),
  helper.accessor('priority', {
    header: 'Priority',
    sortDescFirst: true,
    cell: ({ getValue }) => <PriorityMark priority={getValue()} />,
  }),
  helper.accessor('requester', { header: 'Requester', cell: ({ getValue }) => getValue().displayName }),
  helper.accessor('assignee', {
    header: 'Assignee',
    cell: ({ getValue }) => {
      const assignee = getValue();
      return assignee ? (
        <span className="flex items-center gap-2">
          <Avatar name={assignee.displayName} className="size-5 text-[0.625rem]" />
          <span className="truncate">{assignee.displayName}</span>
        </span>
      ) : (
        <span className="text-muted-foreground">Unassigned</span>
      );
    },
  }),
  helper.accessor('department', {
    header: 'Department',
    cell: ({ row: { original } }) => (
      <>
        <span className="block truncate">{original.department.name}</span>
        {original.team && (
          <span className="block truncate text-xs text-muted-foreground">{original.team.name}</span>
        )}
      </>
    ),
  }),
  helper.accessor('dueAt', {
    header: 'Due',
    cell: ({ row: { original } }) => <DueDate dueAt={original.dueAt} status={original.status} />,
  }),
  helper.accessor('updatedAt', {
    header: 'Updated',
    sortDescFirst: true,
    cell: ({ getValue }) => <Timestamp value={getValue()} />,
  }),
]);

/** A narrow list drops columns. What matters most from them then appears under the subject. */
const columnClasses: Record<string, string> = {
  subject: 'w-full max-w-0 min-w-56',
  status: '@max-2xl:hidden',
  priority: '@max-2xl:hidden',
  requester: '@max-5xl:hidden max-w-40 truncate',
  assignee: '@max-3xl:hidden max-w-44',
  department: '@max-[76rem]:hidden max-w-44',
  dueAt: '@max-4xl:hidden whitespace-nowrap',
  updatedAt: '@max-4xl:hidden whitespace-nowrap text-muted-foreground',
};

interface TicketTableProps {
  tickets: TicketListItem[];
  /** For example "-updatedAt". */
  sort: string;
  onSortChange: (sort: string) => void;
  hideRequester: boolean;
}

export function TicketTable({ tickets, sort, onSortChange, hideRequester }: TicketTableProps) {
  const sorting: SortingState = [{ id: sort.replace(/^-/, ''), desc: sort.startsWith('-') }];

  const table = useTable({
    features,
    columns,
    data: tickets,
    getRowId: (ticket) => ticket.id,
    manualSorting: true,
    enableMultiSort: false,
    enableSortingRemoval: false,
    // Otherwise the first row's value decides, and an empty due date would put the latest one first.
    sortDescFirst: false,
    state: { sorting },
    onSortingChange: (updater) => {
      const [next] = typeof updater === 'function' ? updater(sorting) : updater;
      if (next) onSortChange(`${next.desc ? '-' : ''}${next.id}`);
    },
  });
  const isShown = (columnId: string) => !(hideRequester && columnId === 'requester');

  return (
    <table className="w-full text-sm">
      <thead className="border-b text-left text-xs text-muted-foreground @max-2xl:sr-only">
        {table.getHeaderGroups().map((group) => (
          <tr key={group.id}>
            {group.headers
              .filter((header) => isShown(header.column.id))
              .map((header) => {
                const direction = header.column.getIsSorted();
                const Icon = direction === 'asc' ? ArrowUpIcon : ArrowDownIcon;

                return (
                  <th
                    key={header.id}
                    scope="col"
                    aria-sort={
                      direction === false ? undefined : direction === 'asc' ? 'ascending' : 'descending'
                    }
                    className={cn('p-0 font-medium', columnClasses[header.column.id])}
                  >
                    <button
                      type="button"
                      className={cn(
                        'group flex h-9 w-full items-center gap-1 px-3 outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset',
                        direction !== false && 'text-foreground',
                      )}
                      onClick={header.column.getToggleSortingHandler()}
                    >
                      <table.FlexRender header={header} />
                      <Icon
                        aria-hidden
                        className={cn(
                          'size-3',
                          direction === false &&
                            'opacity-0 group-hover:opacity-50 group-focus-visible:opacity-50',
                        )}
                      />
                    </button>
                  </th>
                );
              })}
          </tr>
        ))}
      </thead>
      <tbody className="divide-y">
        {table.getRowModel().rows.map((row) => (
          <tr key={row.id} className="relative hover:bg-muted/60 has-[a:focus-visible]:bg-muted/60">
            {row
              .getAllCells()
              .filter((cell) => isShown(cell.column.id))
              .map((cell) => (
                <td key={cell.id} className={cn('px-3 py-2.5 align-middle', columnClasses[cell.column.id])}>
                  <table.FlexRender cell={cell} />
                </td>
              ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function SubjectCell({ ticket }: { ticket: TicketListItem }) {
  return (
    <>
      {/* The link covers the whole row, which stays one stop for the keyboard. */}
      <Link
        to={`/tickets/${ticket.id}`}
        className="block truncate font-medium outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset @max-2xl:whitespace-normal"
      >
        {ticket.subject}
      </Link>
      <span className="mt-0.5 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-muted-foreground">
        <span className="font-mono">{ticket.number}</span>
        <span className="@min-[76rem]:hidden">{ticket.department.name}</span>
        <span className="@4xl:hidden">
          updated <Timestamp value={ticket.updatedAt} />
        </span>
      </span>
      <span className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs @2xl:hidden">
        <TicketStatusBadge status={ticket.status} />
        <PriorityMark priority={ticket.priority} />
        {ticket.assignee && <span className="text-muted-foreground">{ticket.assignee.displayName}</span>}
      </span>
    </>
  );
}
