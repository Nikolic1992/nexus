import { formatDateTime } from '@/lib/format';
import { statusLabels } from './labels';
import { type HistoryEntry, slaKinds, ticketStatuses } from './schemas/ticket.schemas';
import { slaKindLabels } from './sla';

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
  SlaApproaching: 'noticed a deadline coming up',
  SlaBreached: 'noticed a missed deadline',
  Escalated: 'escalated the ticket',
  RuleApplied: 'applied a workflow rule',
  AutomationFailed: 'could not carry out an automation',
};

/** Why a ticket was escalated. */
const triggers: Record<string, string> = {
  Approaching: 'The deadline is close',
  Breached: 'The deadline was missed',
};

type Event = Pick<HistoryEntry, 'action' | 'isInternal' | 'changes'>;

/** Who did something. Without a person it was NEXUS itself: a rule, an escalation or a deadline. */
export function actorName(actor: HistoryEntry['actor']): string {
  return actor?.displayName ?? 'NEXUS';
}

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

  const target = event.action === 'SlaBreached' && changed('target')?.to;
  if (target) return `noticed a missed deadline: ${displayValue('target', target).toLowerCase()}`;

  const rule = event.action === 'RuleApplied' && changed('rule')?.to;
  if (rule) return `applied the rule “${rule}”`;

  return headlineOf(event);
}

export function displayValue(field: string, value: string): string {
  if (field === 'dueAt' || field === 'deadline') return formatDateTime(value);
  if (field === 'trigger') return triggers[value] ?? value;
  const kind = field === 'target' && slaKinds.find((name) => name === value);
  if (kind) return slaKindLabels[kind];
  const status = field === 'status' && ticketStatuses.find((name) => name === value);
  return status ? statusLabels[status].label : value;
}
