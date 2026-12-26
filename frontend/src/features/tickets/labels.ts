import type { Tone } from '@/components/status-badge';
import type { TicketPriority, TicketStatus } from './schemas/ticket.schemas';

export const statusLabels: Record<TicketStatus, { label: string; tone: Tone }> = {
  New: { label: 'New', tone: 'info' },
  Open: { label: 'Open', tone: 'info' },
  Reopened: { label: 'Reopened', tone: 'info' },
  InProgress: { label: 'In progress', tone: 'progress' },
  PendingCustomer: { label: 'Waiting for requester', tone: 'warning' },
  PendingInternal: { label: 'Waiting internally', tone: 'warning' },
  Resolved: { label: 'Resolved', tone: 'success' },
  Closed: { label: 'Closed', tone: 'neutral' },
};

/** What choosing a status does, in the words of a button. */
export const statusActions: Record<TicketStatus, string> = {
  New: 'Mark as new',
  Open: 'Mark as open',
  Reopened: 'Reopen',
  InProgress: 'Start work',
  PendingCustomer: 'Wait for requester',
  PendingInternal: 'Wait for a colleague',
  Resolved: 'Resolve',
  Closed: 'Close',
};

export const priorityLabels: Record<TicketPriority, { level: number; className: string }> = {
  Critical: { level: 4, className: 'text-tone-danger-solid' },
  High: { level: 3, className: 'text-tone-warning-solid' },
  Medium: { level: 2, className: 'text-tone-info-solid' },
  Low: { level: 1, className: 'text-tone-neutral-solid' },
};

/** A due date matters only while there is work left. */
export function isOverdue({ dueAt, status }: { dueAt: string | null; status: TicketStatus }): boolean {
  return dueAt !== null && status !== 'Resolved' && status !== 'Closed' && new Date(dueAt) < new Date();
}
