import { CircleCheckIcon, CircleXIcon } from 'lucide-react';
import { Timestamp } from '@/components/timestamp';
import { formatDateTime, formatWorkingTime } from '@/lib/format';
import type { SlaTarget } from '../schemas/ticket.schemas';
import { slaKindLabels } from '../sla';
import { SlaCountdown } from './sla-countdown';

/** What the SLA policy asks for, and how it stands. Only people who work on the ticket receive targets. */
export function TicketTargets({ targets }: { targets: readonly SlaTarget[] }) {
  return (
    <section aria-labelledby="sla-heading" className="px-4 py-4 text-sm">
      <h2 id="sla-heading" className="mb-3 font-medium">
        Service level
      </h2>
      {targets.length === 0 ? (
        <p className="text-muted-foreground">No target applies to this ticket.</p>
      ) : (
        <ul className="space-y-3">
          {targets.map((target) => (
            <li key={target.kind}>
              <p className="flex items-center justify-between gap-3">
                <span className="text-muted-foreground">{slaKindLabels[target.kind]}</span>
                <Standing target={target} />
              </p>
              <p className="mt-0.5 flex justify-between gap-3 text-xs text-muted-foreground tabular-nums">
                <span title="Working time that the policy allows">
                  Target {formatWorkingTime(target.targetMinutes)}
                </span>
                {target.completedAt ? (
                  <Timestamp value={target.completedAt} />
                ) : (
                  target.dueAt && <span>{formatDateTime(target.dueAt)}</span>
                )}
              </p>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function Standing({ target: { state, isMissed, ...target } }: { target: SlaTarget }) {
  if (state !== null) return <SlaCountdown sla={{ ...target, state }} />;

  const Icon = isMissed ? CircleXIcon : CircleCheckIcon;
  return (
    <span
      className={`inline-flex items-center gap-1.5 font-medium ${isMissed ? 'text-tone-danger' : 'text-tone-success'}`}
    >
      <Icon aria-hidden className="size-3.5 shrink-0" />
      {isMissed ? 'Missed' : 'Met'}
    </span>
  );
}
