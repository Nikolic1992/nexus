import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { TriangleAlertIcon } from 'lucide-react';
import { type ReactNode, useId } from 'react';
import { Link } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { Skeleton } from '@/components/ui/skeleton';
import { type ListSearch, ticketListPath } from '@/features/tickets/list-search';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { formatDuration } from '@/lib/format';
import { type Period, periodTitle, previousTitle } from '../period';
import { dashboardQueries } from '../queries/dashboard.options';
import type { DashboardSummary } from '../schemas/dashboard.schemas';

/** Two kinds of number that are easily confused: what happened during the period, and what is open now. */
export function KeyFigures({ period }: { period: Period }) {
  const { data, error, isFetching, isPlaceholderData, refetch } = useQuery(dashboardQueries.summary(period));

  if (error) return <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />;

  return (
    <div
      aria-busy={isPlaceholderData}
      className={cn(
        'grid overflow-hidden rounded-lg border bg-card transition-opacity @max-4xl:divide-y @4xl:grid-cols-2 @4xl:divide-x',
        isPlaceholderData && 'opacity-60',
      )}
    >
      <PeriodFigures period={period} summary={data} />
      <CurrentFigures summary={data} />
    </div>
  );
}

function PeriodFigures({ period, summary }: { period: Period; summary: DashboardSummary | undefined }) {
  const days = summary?.period;
  const before = previousTitle(period);
  const resolved = days && { resolvedFrom: days.from, resolvedTo: days.to };

  return (
    <Group title={periodTitle(period)}>
      <Figure
        label="Total tickets"
        value={summary && formatCount(summary.created.current)}
        note={summary && compare(summary.created, before)}
        search={days && { createdFrom: days.from, createdTo: days.to }}
      />
      <Figure
        label="Resolved"
        value={summary && formatCount(summary.resolved.current)}
        note={summary && compare(summary.resolved, before)}
        search={resolved}
      />
      <Figure
        label="Average time to resolve"
        value={
          summary &&
          (summary.averageResolutionMinutes.current === null
            ? '–'
            : formatDuration(summary.averageResolutionMinutes.current))
        }
        note={summary && compare(summary.averageResolutionMinutes, before, formatDuration)}
        search={summary?.resolved.current ? resolved : undefined}
      />
      {summary?.slaCompliance !== null && (
        <Figure
          label="SLA compliance"
          value={summary && complianceOf(summary.slaCompliance.current)}
          note={summary && complianceNote(summary.slaCompliance, before)}
          search={undefined}
        />
      )}
    </Group>
  );
}

function CurrentFigures({ summary }: { summary: DashboardSummary | undefined }) {
  return (
    <Group title="Right now">
      <Figure
        label="Open"
        value={summary && formatCount(summary.open)}
        note="Neither resolved nor closed"
        search={{ status: unfinishedStatuses }}
      />
      <Figure
        label="Unassigned"
        value={summary && formatCount(summary.unassigned)}
        note="Open and without an owner"
        search={{ status: unfinishedStatuses, assignee: ['none'] }}
      />
      <Figure
        label="Overdue"
        value={summary && formatCount(summary.overdue)}
        note="Open and past the due date"
        search={{ overdue: true }}
        isAlarming={summary !== undefined && summary.overdue > 0}
      />
      {summary?.slaBreached !== null && (
        <Figure
          label="SLA breached"
          value={summary && formatCount(summary.slaBreached)}
          note="Open and past an SLA deadline"
          search={{ sla: ['Breached'] }}
          isAlarming={summary !== undefined && summary.slaBreached > 0}
        />
      )}
    </Group>
  );
}

function Group({ title, children }: { title: string; children: ReactNode }) {
  const id = useId();

  return (
    <section aria-labelledby={id} className="min-w-0">
      <h2 id={id} className="px-4 pt-3 text-xs font-medium text-muted-foreground">
        {title}
      </h2>
      <ul className="grid grid-cols-2 has-[>:nth-child(3):last-child]:@lg:grid-cols-3 has-[>:nth-child(4)]:@xl:grid-cols-4 has-[>:nth-child(4)]:@4xl:grid-cols-2 has-[>:nth-child(4)]:@7xl:grid-cols-4">
        {children}
      </ul>
    </section>
  );
}

interface FigureProps {
  label: string;
  /** Undefined while loading. */
  value: string | undefined;
  note: string | undefined;
  search: Partial<ListSearch> | undefined;
  isAlarming?: boolean;
}

function Figure({ label, value, note, search, isAlarming = false }: FigureProps) {
  const content = (
    <>
      <span className="block text-sm">{label}</span>
      <span className="mt-1 flex items-center gap-2 text-2xl font-semibold">
        {value ?? <Skeleton className="my-1 h-6 w-14" />}
        {isAlarming && <TriangleAlertIcon aria-hidden className="size-4 text-tone-danger-solid" />}
      </span>
      <span className="mt-1 block text-xs text-pretty text-muted-foreground">
        {note ?? <Skeleton className="h-4 w-24" />}
      </span>
    </>
  );

  return (
    <li className="flex @max-lg:first:not-nth-last-4:col-span-2">
      {search && value !== undefined ? (
        <Link
          to={ticketListPath(search)}
          className="flex-1 px-4 pt-2 pb-4 outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset"
        >
          {content}
        </Link>
      ) : (
        <div className="flex-1 px-4 pt-2 pb-4">{content}</div>
      )}
    </li>
  );
}

/** "Up from 12 in the previous 30 days". Whether more is good or bad is for the reader to say. */
function compare(
  { current, previous }: { current: number | null; previous: number | null },
  before: string,
  show: (value: number) => string = formatCount,
): string {
  if (previous === null) return `None ${before}`;
  if (current === null) return `${show(previous)} ${before}`;
  if (current === previous) return `The same ${before}`;
  return `${current > previous ? 'Up' : 'Down'} from ${show(previous)} ${before}`;
}

type SlaCount = NonNullable<DashboardSummary['slaCompliance']>['current'];

/** Rounded down, so that only a period without any miss is called 100%. */
function complianceOf({ met, missed }: SlaCount): string {
  return met + missed === 0 ? '–' : `${Math.floor((100 * met) / (met + missed))}%`;
}

function complianceNote(
  { current, previous }: NonNullable<DashboardSummary['slaCompliance']>,
  before: string,
): string {
  const total = current.met + current.missed;
  const now =
    total === 0 ? 'No target was due' : `${formatCount(current.met)} of ${formatCount(total)} targets met`;
  return previous.met + previous.missed === 0 ? now : `${now}, ${complianceOf(previous)} ${before}`;
}

function formatCount(value: number): string {
  return value.toLocaleString('en-GB');
}
