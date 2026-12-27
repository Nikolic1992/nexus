import { displayValue } from '@/features/tickets/activity-text';
import type { Notification } from './schemas/notification.schemas';

/** What happened, as a whole sentence: "Ana Marković set the priority to High". */
export function textOf({ kind, actor, changes }: Pick<Notification, 'kind' | 'actor' | 'changes'>): string {
  const who = actor?.displayName ?? 'NEXUS';
  const now = (field: string) => changes.find((change) => change.field === field)?.to;
  const target = displayValue('target', now('target') ?? '').toLowerCase();

  switch (kind) {
    case 'Assigned':
      return `${who} assigned this ticket to you`;
    case 'PriorityChanged':
      return `${who} set the priority to ${now('priority') ?? 'another one'}`;
    case 'Commented':
      return `${who} replied`;
    case 'Mentioned':
      return `${who} mentioned you in an internal note`;
    case 'SlaApproaching':
      return `The deadline for the ${target || 'SLA'} is close`;
    case 'SlaBreached':
      return `The deadline for the ${target || 'SLA'} was missed`;
    case 'Resolved':
      return `${who} resolved this ticket`;
    default:
      return `${who} changed this ticket`;
  }
}

/** In the words of a choice: "Tell me when …" */
export const preferenceLabels: Record<string, { label: string; description: string }> = {
  Assigned: { label: 'A ticket is assigned to you', description: 'By a colleague or by a workflow rule.' },
  PriorityChanged: {
    label: 'The priority changes',
    description: 'Of tickets that you asked for, work on or watch.',
  },
  Commented: {
    label: 'Somebody replies',
    description: 'On tickets that you asked for, work on or watch.',
  },
  Mentioned: { label: 'A colleague mentions you', description: 'In an internal note.' },
  SlaApproaching: {
    label: 'An SLA deadline is close',
    description: 'Of tickets that you work on or watch, and of your team when nobody has them.',
  },
  SlaBreached: {
    label: 'An SLA deadline was missed',
    description: 'Of tickets that you work on or watch, and of your team when nobody has them.',
  },
  Resolved: { label: 'A ticket is resolved', description: 'That you asked for, work on or watch.' },
};
