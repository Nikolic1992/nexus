import { permissionLabel, roleLabel } from '@/features/auth/labels';
import { displayValue } from '@/features/tickets/activity-text';
import type { AuditEntry } from './schemas/operations.schemas';

/** What the log speaks of, in the order of the filter. */
export const entityLabels: Record<string, string> = {
  Ticket: 'Tickets',
  User: 'Users',
  Role: 'Roles',
  Department: 'Departments',
  Team: 'Teams',
  Category: 'Categories',
  Article: 'Help articles',
  SlaPolicy: 'SLA policies',
  BusinessHours: 'Business hours',
  WorkflowRule: 'Workflow rules',
  Settings: 'Settings',
  FailedWork: 'Failed work',
};

const nouns: Record<string, string> = {
  Ticket: 'ticket',
  User: 'account of',
  Role: 'role',
  Department: 'department',
  Team: 'team',
  Category: 'category',
  Article: 'help article',
  SlaPolicy: 'SLA policy',
  BusinessHours: 'business hours',
  WorkflowRule: 'workflow rule',
  Settings: 'settings of',
  FailedWork: 'failed work',
};

/** Where "changed the …" does not say it. */
const headlines: Record<string, string> = {
  'ticket.created': 'opened the ticket',
  'ticket.edited': 'edited the ticket',
  'ticket.priority_changed': 'changed the priority of',
  'ticket.assignment_changed': 'changed the assignment of',
  'ticket.status_changed': 'changed the status of',
  'ticket.comment_added': 'wrote on',
  'ticket.attachment_added': 'attached a file to',
  'ticket.related_ticket_added': 'linked a ticket to',
  'ticket.related_ticket_removed': 'removed a link from',
  'ticket.sla_approaching': 'noticed a deadline coming up on',
  'ticket.sla_breached': 'noticed a missed deadline on',
  'ticket.escalated': 'escalated the ticket',
  'ticket.rule_applied': 'applied a workflow rule to',
  'ticket.automation_failed': 'could not carry out an automation on',
  'user.registered': 'registered the account of',
  'user.renamed': 'changed the name on the account of',
  'user.password_changed': 'changed the password of',
  'user.signed_out_everywhere': 'signed out everywhere:',
  'user.deactivated': 'deactivated the account of',
  'role.changed': 'changed the permissions of',
  'team.member_added': 'added somebody to the team',
  'team.member_removed': 'removed somebody from the team',
  'failed_work.retried': 'had failed work tried again:',
};

const verbs: Record<string, string> = { created: 'created', changed: 'changed', deleted: 'deleted' };

/** What somebody did, to follow their name and to come before that of the thing. */
export function headlineOf({ action, entityType }: Pick<AuditEntry, 'action' | 'entityType'>): string {
  const known = headlines[action];
  if (known) return known;
  const verb = action.split('.').at(-1) ?? action;
  return `${verbs[verb] ?? verb.replaceAll('_', ' ')} the ${nouns[entityType] ?? entityType}`;
}

const fieldLabels: Record<string, string> = {
  body: 'Text',
  dueAt: 'Due',
  slaDueAt: 'SLA deadline',
  relatedTicket: 'Linked ticket',
  attachment: 'File',
  displayName: 'Name',
  timeZone: 'Time zone',
  ticketsReleased: 'Tickets without an assignee',
};

/** "businessHours" becomes "Business hours". */
export function fieldLabel(field: string): string {
  const words = field.replaceAll(/([A-Z])/g, ' $1').toLowerCase();
  return fieldLabels[field] ?? words.charAt(0).toUpperCase() + words.slice(1);
}

export function valueText(field: string, value: string): string {
  if (field === 'permission') return permissionLabel(value);
  if (field === 'role') return roleLabel(value);
  return displayValue(field, value);
}
