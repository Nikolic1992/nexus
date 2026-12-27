import { formatDateTime } from '@/lib/format';
import { statusLabels } from './labels';
import { type HistoryEntry, ticketStatuses } from './schemas/ticket.schemas';

const headlines: Record<string, string> = {
  Created: 'opened the ticket',
  Edited: 'edited the ticket',
  PriorityChanged: 'changed the priority',
  AssignmentChanged: 'changed the assignment',
  StatusChanged: 'changed the status',
  AttachmentAdded: 'attached a file',
  RelatedTicketAdded: 'linked a ticket',
  RelatedTicketRemoved: 'removed a link',
  Deleted: 'deleted the ticket',
};

type Event = Pick<HistoryEntry, 'action' | 'isInternal' | 'changes'>;

/** What somebody did, to follow their name: "changed the status". The changes are shown separately. */
export function headlineOf({ action, isInternal }: Event): string {
  if (action === 'CommentAdded') return isInternal ? 'wrote an internal note' : 'replied';
  return headlines[action] ?? 'changed the ticket';
}

/** The same with its result, for a line without details: "set the status to Resolved". */
export function summaryOf(event: Event): string {
  const changed = (field: string) => event.changes.find((change) => change.field === field);

  const status = event.action === 'StatusChanged' && changed('status')?.to;
  if (status) return `set the status to ${displayValue('status', status)}`;

  const priority = event.action === 'PriorityChanged' && changed('priority')?.to;
  if (priority) return `set the priority to ${priority}`;

  const assignee = event.action === 'AssignmentChanged' && changed('assignee');
  if (assignee)
    return assignee.to === null ? 'removed the assignee' : `assigned the ticket to ${assignee.to}`;

  return headlineOf(event);
}

export function displayValue(field: string, value: string): string {
  if (field === 'dueAt') return formatDateTime(value);
  const status = field === 'status' && ticketStatuses.find((name) => name === value);
  return status ? statusLabels[status].label : value;
}
