import { cn } from 'cn';
import { CirclePauseIcon, ClockAlertIcon, ClockIcon, type LucideIcon, TriangleAlertIcon } from 'lucide-react';
import { useNow } from '@/lib/use-now';
import type { SlaState, TicketSla } from '../schemas/ticket.schemas';
import { countdownOf, currentState, explanationOf, slaKindLabels, slaStateLabels } from '../sla';

const looks: Record<SlaState, { icon: LucideIcon; className: string }> = {
  Breached: { icon: TriangleAlertIcon, className: 'font-medium text-tone-danger' },
  AtRisk: { icon: ClockAlertIcon, className: 'font-medium text-tone-warning' },
  OnTrack: { icon: ClockIcon, className: 'text-foreground' },
  Paused: { icon: CirclePauseIcon, className: 'text-muted-foreground' },
};

interface SlaCountdownProps {
  sla: TicketSla;
  /** Says which target it is. Left out where that is written beside it. */
  withKind?: boolean;
  className?: string;
}

/** The time that is left, by the clock on the wall. The state has a word for those who cannot see the icon. */
export function SlaCountdown({ sla, withKind = false, className }: SlaCountdownProps) {
  const now = useNow();
  const state = currentState(sla, now);
  const { icon: Icon, className: look } = looks[state];

  return (
    <span
      title={explanationOf(sla)}
      className={cn('inline-flex max-w-full items-center gap-1.5 tabular-nums', look, className)}
    >
      <Icon aria-hidden className="size-3.5 shrink-0" />
      <span className="sr-only">
        {slaStateLabels[state].label}
        {withKind ? `, ${slaKindLabels[sla.kind].toLowerCase()}` : ''}:
      </span>
      <span className="truncate">{countdownOf(sla, now)}</span>
    </span>
  );
}
