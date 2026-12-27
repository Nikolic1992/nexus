import type { Tone } from '@/components/status-badge';
import { formatWorkingTime } from '@/lib/format';
import type { escalationTriggers, RunOutcome, SlaPolicy, WorkflowRule } from './schemas/sla.schemas';

export const triggerLabels: Record<(typeof escalationTriggers)[number], string> = {
  Approaching: 'Nearly due',
  Breached: 'Missed',
};

export const outcomeLabels: Record<RunOutcome, { label: string; tone: Tone }> = {
  Applied: { label: 'Applied', tone: 'success' },
  Unchanged: { label: 'Nothing to change', tone: 'neutral' },
  Failed: { label: 'Failed', tone: 'danger' },
};

/** "Critical or High · IT Support · Hardware" */
export function conditionsOf({ priorities, department, category }: WorkflowRule): string {
  const known = [
    priorities.length > 0 && priorities.join(' or '),
    department?.name,
    category && `category ${category.name}`,
  ];
  return known.filter(Boolean).join(' · ');
}

/** "Hand to IT Escalation, Priya Nair · Set priority to High" */
export function actionsOf({ team, assignee, setPriority }: WorkflowRule): string {
  const known = [
    team && `Hand to ${team.name}${assignee ? `, ${assignee.displayName}` : ''}`,
    setPriority && `Set priority to ${setPriority}`,
  ];
  return known.filter(Boolean).join(' · ');
}

/** The shortest and the longest target: "30 min – 16 h". */
export function rangeOf(
  targets: SlaPolicy['targets'],
  kind: 'firstResponseMinutes' | 'resolutionMinutes',
): string {
  const minutes = targets.flatMap((target) => target[kind] ?? []);
  if (minutes.length === 0) return 'Not measured';
  const [least, most] = [Math.min(...minutes), Math.max(...minutes)];
  return least === most
    ? formatWorkingTime(least)
    : `${formatWorkingTime(least)} – ${formatWorkingTime(most)}`;
}
