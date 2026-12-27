import type { Tone } from '@/components/status-badge';
import { formatDateTime, formatTimeLeft, formatWorkingTime } from '@/lib/format';
import type { SlaKind, SlaState, SlaTarget, TicketSla } from './schemas/ticket.schemas';

export const slaKindLabels: Record<SlaKind, string> = {
  FirstResponse: 'First response',
  Resolution: 'Resolution',
};

export const slaStateLabels: Record<SlaState, { label: string; tone: Tone }> = {
  Breached: { label: 'Breached', tone: 'danger' },
  AtRisk: { label: 'At risk', tone: 'warning' },
  OnTrack: { label: 'On track', tone: 'success' },
  Paused: { label: 'Paused', tone: 'neutral' },
};

/** Breached as soon as the deadline passes, without waiting for the server to say so. */
export function currentState({ state, dueAt }: Pick<TicketSla, 'state' | 'dueAt'>, now: number): SlaState {
  return state !== 'Paused' && dueAt !== null && new Date(dueAt).getTime() <= now ? 'Breached' : state;
}

/** "1 h 20 min left", "3 h late" or "Paused, 4 h left". */
export function countdownOf(sla: TicketSla, now: number): string {
  if (sla.state === 'Paused') {
    return sla.remainingMinutes === null
      ? 'Paused'
      : `Paused, ${formatWorkingTime(sla.remainingMinutes)} left`;
  }

  // A target that the working hours never reach has no deadline.
  if (sla.dueAt === null) return 'No deadline';
  const left = new Date(sla.dueAt).getTime() - now;
  return left <= 0 ? `${formatTimeLeft(-left)} late` : `${formatTimeLeft(left)} left`;
}

/** What the countdown leaves out, for whoever points at it. */
export function explanationOf(sla: TicketSla): string {
  const target = slaKindLabels[sla.kind];
  if (sla.state === 'Paused') return `${target}: the clock stands still while the requester has to answer`;
  return sla.dueAt === null ? target : `${target} due ${formatDateTime(sla.dueAt)}`;
}

/** No deadline is later than any other. */
const deadlineOf = ({ dueAt }: TicketSla) => (dueAt === null ? Infinity : new Date(dueAt).getTime());

const urgency: readonly SlaState[] = ['Breached', 'AtRisk', 'OnTrack', 'Paused'];

/** The target to look at first: the worst state, and in it the earliest deadline. As the list does it. */
export function mostUrgent(targets: readonly SlaTarget[], now: number): TicketSla | undefined {
  return targets
    .flatMap(({ kind, state, dueAt, remainingMinutes }) =>
      state === null ? [] : [{ kind, state: currentState({ state, dueAt }, now), dueAt, remainingMinutes }],
    )
    .toSorted((a, b) => {
      const byState = urgency.indexOf(a.state) - urgency.indexOf(b.state);
      if (byState !== 0) return byState;
      return deadlineOf(a) < deadlineOf(b) ? -1 : 1;
    })[0];
}
