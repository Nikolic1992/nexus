import { ChevronDownIcon, DownloadIcon, UserRoundPlusIcon } from 'lucide-react';
import { useState } from 'react';
import type { RowSelection } from '@/components/data-table/use-row-selection';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { useCurrentUser } from '@/features/auth/current-user';
import type { TicketCriteria } from '../list-search';
import {
  type TicketListItem,
  ticketPriorities,
  type TicketStatus,
  ticketStatuses,
} from '../schemas/ticket.schemas';
import { BulkDialog, type BulkIntent } from './bulk-dialog';
import { PriorityMark, TicketStatusBadge } from './ticket-badges';

/** How many tickets the server accepts one by one. */
const MAX_SELECTED = 500;

interface BulkActionsProps {
  tableId: string;
  selection: RowSelection<TicketListItem>;
  /** The filters of the list, which stand for the tickets when all of them are selected. */
  criteria: TicketCriteria;
  isExporting: boolean;
  onExport: () => void;
}

/** What this person may do with the selected tickets. The server decides again for each of them. */
export function BulkActions({ tableId, selection, criteria, isExporting, onExport }: BulkActionsProps) {
  const { permissions } = useCurrentUser();
  const mayUpdate = permissions.includes('tickets.update');
  // Everything that matches is sent as filters, so only a list of tickets has a limit.
  const isTooManyToList = !selection.isAll && selection.count > MAX_SELECTED;
  const [intent, setIntent] = useState<BulkIntent>();

  const statuses = ticketStatuses.filter((status) => {
    if (status === 'New') return false;
    if (status === 'Closed') return permissions.includes('tickets.close');
    return status === 'Reopened' ? permissions.includes('tickets.reopen') : mayUpdate;
  });

  return (
    <>
      {permissions.includes('tickets.assign') && (
        <Button
          variant="outline"
          size="sm"
          onClick={() => {
            setIntent({ kind: 'placement' });
          }}
        >
          <UserRoundPlusIcon aria-hidden className="max-sm:hidden" />
          Assign
        </Button>
      )}
      {statuses.length > 0 && (
        <ChoiceMenu
          label="Status"
          options={statuses}
          render={(status: TicketStatus) => <TicketStatusBadge status={status} />}
          onChoose={(status) => {
            setIntent({ kind: 'status', status });
          }}
        />
      )}
      {mayUpdate && (
        <ChoiceMenu
          label="Priority"
          options={ticketPriorities}
          render={(priority) => <PriorityMark priority={priority} />}
          onChoose={(priority) => {
            setIntent({ kind: 'priority', priority });
          }}
        />
      )}
      <Button
        variant="outline"
        size="sm"
        disabled={isExporting || isTooManyToList}
        title={
          isTooManyToList
            ? `Select at most ${MAX_SELECTED} tickets, or all that match, to export them.`
            : undefined
        }
        onClick={onExport}
      >
        <DownloadIcon aria-hidden className="max-sm:hidden" />
        {isExporting ? 'Exporting…' : 'Export'}
      </Button>
      {intent && (
        <BulkDialog
          tableId={tableId}
          intent={intent}
          selection={selection}
          criteria={criteria}
          onClose={(isDone) => {
            setIntent(undefined);
            // Its versions are out of date now, so changing the same tickets again starts with a new choice.
            if (isDone) selection.clear();
          }}
        />
      )}
    </>
  );
}

function ChoiceMenu<T extends string>({
  label,
  options,
  render,
  onChoose,
}: {
  label: string;
  options: readonly T[];
  render: (option: T) => React.ReactNode;
  onChoose: (option: T) => void;
}) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="outline" size="sm" aria-label={`Change ${label.toLowerCase()}`}>
          {label}
          <ChevronDownIcon aria-hidden className="text-muted-foreground" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-44">
        {options.map((option) => (
          <DropdownMenuItem
            key={option}
            onSelect={() => {
              onChoose(option);
            }}
          >
            {render(option)}
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
