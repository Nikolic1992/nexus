import { Avatar } from '@/components/avatar';
import { dataTableColumns } from '@/components/data-table/features';
import { Timestamp } from '@/components/timestamp';
import type { TicketListItem } from '../schemas/ticket.schemas';
import { slaKindLabels } from '../sla';
import { SlaCountdown } from './sla-countdown';
import { SubjectCell } from './subject-cell';
import { DueDate, PriorityMark, TicketStatusBadge } from './ticket-badges';

const helper = dataTableColumns<TicketListItem>();

// The identifiers are the sort fields of the API. All sorting happens there.
export const ticketColumns = helper.columns([
  helper.accessor('subject', {
    header: 'Ticket',
    meta: { label: 'Ticket' },
    cell: ({ row, table }) => (
      <SubjectCell ticket={row.original} crowdedOut={table.options.meta?.crowdedOut ?? new Set()} />
    ),
  }),
  helper.accessor('status', {
    header: 'Status',
    meta: { label: 'Status' },
    size: 180,
    cell: ({ getValue }) => <TicketStatusBadge status={getValue()} />,
  }),
  helper.accessor('priority', {
    header: 'Priority',
    meta: { label: 'Priority' },
    size: 100,
    sortDescFirst: true,
    cell: ({ getValue }) => <PriorityMark priority={getValue()} />,
  }),
  helper.accessor('sla', {
    id: 'slaDueAt',
    header: 'SLA',
    meta: { label: 'SLA', from: 896 },
    size: 150,
    cell: ({ getValue }) => {
      const sla = getValue();
      return sla ? (
        <>
          <SlaCountdown sla={sla} />
          <span className="block truncate text-xs text-muted-foreground">{slaKindLabels[sla.kind]}</span>
        </>
      ) : (
        <span className="text-muted-foreground">–</span>
      );
    },
  }),
  helper.accessor('requester', {
    header: 'Requester',
    meta: { label: 'Requester', from: 1360 },
    size: 150,
    cell: ({ getValue }) => <span className="block truncate">{getValue().displayName}</span>,
  }),
  helper.accessor('assignee', {
    header: 'Assignee',
    meta: { label: 'Assignee', from: 768 },
    size: 165,
    cell: ({ getValue }) => {
      const assignee = getValue();
      return assignee ? (
        <span className="flex items-center gap-2">
          <Avatar name={assignee.displayName} className="size-5 shrink-0 text-[0.625rem]" />
          <span className="truncate">{assignee.displayName}</span>
        </span>
      ) : (
        <span className="text-muted-foreground">Unassigned</span>
      );
    },
  }),
  helper.accessor('department', {
    header: 'Department',
    meta: { label: 'Department', from: 1520 },
    size: 160,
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
    meta: { label: 'Due', from: 1040 },
    size: 160,
    cell: ({ row: { original } }) => (
      <span className="block truncate">
        <DueDate dueAt={original.dueAt} status={original.status} />
      </span>
    ),
  }),
  helper.accessor('createdAt', {
    header: 'Created',
    meta: { label: 'Created', isOptional: true },
    size: 120,
    sortDescFirst: true,
    cell: ({ getValue }) => <Timestamp value={getValue()} className="block truncate text-muted-foreground" />,
  }),
  helper.accessor('updatedAt', {
    header: 'Updated',
    meta: { label: 'Updated', from: 1184 },
    size: 120,
    sortDescFirst: true,
    cell: ({ getValue }) => <Timestamp value={getValue()} className="block truncate text-muted-foreground" />,
  }),
]);
