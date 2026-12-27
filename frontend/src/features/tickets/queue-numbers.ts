import type { ListSearch } from './list-search';
import { unfinishedStatuses } from './schemas/ticket.schemas';

export interface QueueNumberKind {
  key: 'open' | 'unassigned' | 'overdue' | 'urgent';
  label: string;
  /** The filters that find what the number counts. */
  search: Partial<ListSearch>;
}

/** What is counted for a queue, here and on the dashboard. */
export const queueNumbers: readonly QueueNumberKind[] = [
  { key: 'open', label: 'Open', search: { status: unfinishedStatuses } },
  { key: 'unassigned', label: 'Unassigned', search: { status: unfinishedStatuses, assignee: ['none'] } },
  { key: 'overdue', label: 'Overdue', search: { overdue: true } },
  { key: 'urgent', label: 'Urgent', search: { status: unfinishedStatuses, priority: ['Critical', 'High'] } },
];
