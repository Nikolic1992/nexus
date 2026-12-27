import { Link } from 'react-router';
import { dataTableColumns } from '@/components/data-table/features';
import { Timestamp } from '@/components/timestamp';
import { queueSearch, ticketListPath } from '../list-search';
import { queueNumbers } from '../queue-numbers';
import { type TicketQueue, unfinishedStatuses } from '../schemas/ticket.schemas';
import { QueueNumber } from './queue-number';

const helper = dataTableColumns<TicketQueue>();

export const queueColumns = helper.columns([
  helper.display({
    id: 'queue',
    header: 'Queue',
    meta: { label: 'Queue' },
    cell: ({ row: { original: queue }, table }) => (
      <>
        <Link
          to={ticketListPath({ ...queueSearch(queue), status: unfinishedStatuses })}
          className="block truncate font-medium outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset"
        >
          {queue.team?.name ?? 'No team yet'}
        </Link>
        <span className="block truncate text-xs text-muted-foreground">{queue.department.name}</span>
        {table.options.meta?.crowdedOut.has('open') && (
          <span className="mt-1.5 flex flex-wrap gap-x-4 gap-y-1 text-xs">
            {queueNumbers.map((number) => (
              <span key={number.key} className="text-muted-foreground">
                {number.label} <QueueNumber queue={queue} number={number} />
              </span>
            ))}
          </span>
        )}
      </>
    ),
  }),
  ...queueNumbers.map((number) =>
    helper.accessor(number.key, {
      header: number.label,
      meta: { label: number.label, align: 'end' },
      size: 110,
      cell: ({ row }) => <QueueNumber queue={row.original} number={number} />,
    }),
  ),
  helper.accessor('waitingSince', {
    header: 'Longest without an assignee',
    meta: { label: 'Longest without an assignee', from: 896 },
    size: 210,
    cell: ({ getValue }) => {
      const since = getValue();
      return since ? (
        <>
          opened <Timestamp value={since} />
        </>
      ) : (
        <span className="text-muted-foreground">–</span>
      );
    },
  }),
]);
