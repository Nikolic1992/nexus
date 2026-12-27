import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { lazy, type ReactNode, Suspense } from 'react';
import { Skeleton } from '@/components/ui/skeleton';
import { NumberLink } from '@/features/tickets/components/number-link';
import { formatDuration } from '@/lib/format';
import { averageUnit, bucketTitle, bucketWords } from '../buckets';
import type { Period } from '../period';
import { dashboardQueries } from '../queries/dashboard.options';
import type { DashboardTrends, TrendPoint } from '../schemas/dashboard.schemas';
import { chartArea } from './chart-style';
import { ChartPanel } from './chart-panel';

// The chart library is larger than the rest of the page, which therefore does not wait for it.
const CreatedResolvedChart = lazy(async () => ({
  default: (await import('./created-resolved-chart')).CreatedResolvedChart,
}));
const ResolutionTimeChart = lazy(async () => ({
  default: (await import('./resolution-time-chart')).ResolutionTimeChart,
}));

export function CreatedResolvedPanel({ period, className }: { period: Period; className?: string }) {
  return (
    <ChartPanel
      title="Created and resolved"
      describe={({ bucketSize }) => `Tickets per ${bucketWords[bucketSize]}`}
      query={useQuery(dashboardQueries.trends(period))}
      isEmpty={({ points }) => points.every((point) => point.created === 0 && point.resolved === 0)}
      emptyText="No ticket was opened or resolved in this period."
      className={className}
      chart={(trends) => (
        <Suspense fallback={<ChartSkeleton />}>
          <CreatedResolvedChart trends={trends} />
        </Suspense>
      )}
      table={(trends) => (
        <TrendTable
          caption="Created and resolved tickets"
          trends={trends}
          columns={[
            { header: 'Created', cell: (point) => <CreatedCount point={point} trends={trends} /> },
            { header: 'Resolved', cell: (point) => <ResolvedCount point={point} trends={trends} /> },
          ]}
        />
      )}
    />
  );
}

export function ResolutionTimePanel({ period, className }: { period: Period; className?: string }) {
  return (
    <ChartPanel
      title="Time to resolve"
      describe={(trends) =>
        `Average in ${averageUnit(trends).name}, by ${bucketWords[trends.bucketSize]} of resolution`
      }
      query={useQuery(dashboardQueries.trends(period))}
      isEmpty={({ points }) => points.every((point) => point.resolved === 0)}
      emptyText="Nothing was resolved in this period."
      className={className}
      chart={(trends) => (
        <Suspense fallback={<ChartSkeleton />}>
          <ResolutionTimeChart trends={trends} />
        </Suspense>
      )}
      table={(trends) => (
        <TrendTable
          caption="Average time to resolve"
          trends={trends}
          columns={[
            {
              header: 'Average',
              cell: ({ averageResolutionMinutes: minutes }) =>
                minutes === null ? <span className="text-muted-foreground">–</span> : formatDuration(minutes),
            },
            { header: 'Resolved', cell: (point) => <ResolvedCount point={point} trends={trends} /> },
          ]}
        />
      )}
    />
  );
}

interface CountProps {
  point: TrendPoint;
  trends: DashboardTrends;
}

// The ticket list filters by day, so a single hour has no list of its own.
function CreatedCount({ point, trends }: CountProps) {
  return (
    <NumberLink
      value={point.created}
      label={`created, ${bucketTitle(point, trends)}`}
      search={trends.bucketSize === 'Hour' ? undefined : { createdFrom: point.from, createdTo: point.to }}
    />
  );
}

function ResolvedCount({ point, trends }: CountProps) {
  return (
    <NumberLink
      value={point.resolved}
      label={`resolved, ${bucketTitle(point, trends)}`}
      search={trends.bucketSize === 'Hour' ? undefined : { resolvedFrom: point.from, resolvedTo: point.to }}
    />
  );
}

function TrendTable({
  caption,
  trends,
  columns,
}: {
  caption: string;
  trends: DashboardTrends;
  columns: readonly { header: string; cell: (point: TrendPoint) => ReactNode }[];
}) {
  return (
    <table className="w-full text-sm">
      <caption className="sr-only">{caption}</caption>
      <thead className="sticky top-0 bg-card text-xs text-muted-foreground">
        <tr>
          <th scope="col" className="px-4 py-2 text-left font-medium capitalize">
            {bucketWords[trends.bucketSize]}
          </th>
          {columns.map(({ header }) => (
            <th key={header} scope="col" className="px-4 py-2 text-right font-medium">
              {header}
            </th>
          ))}
        </tr>
      </thead>
      <tbody className="divide-y border-t tabular-nums">
        {trends.points.map((point) => (
          <tr key={point.startsAt}>
            <th scope="row" className="px-4 py-1.5 text-left font-normal">
              {bucketTitle(point, trends)}
            </th>
            {columns.map(({ header, cell }) => (
              <td key={header} className="px-4 py-1.5 text-right">
                {cell(point)}
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function ChartSkeleton() {
  return (
    <div className={cn(chartArea, 'mx-4 mb-4')}>
      <Skeleton className="absolute inset-0" />
    </div>
  );
}
