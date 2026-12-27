import { useQuery } from '@tanstack/react-query';
import { lazy, Suspense } from 'react';
import { bucketWords } from '@/features/dashboard/buckets';
import { ChartPanel } from '@/features/dashboard/components/chart-panel';
import { ChartSkeleton, TrendTable } from '@/features/dashboard/components/trend-table';
import type { Period } from '@/features/dashboard/period';
import { complianceOf, shareOf } from '@/features/dashboard/sla-share';
import { reportQueries } from '../queries/report.options';

// The chart library is larger than the rest of the page, which therefore does not wait for it.
const StepChart = lazy(async () => ({ default: (await import('./step-chart')).StepChart }));

export function BacklogPanel({ period }: { period: Period }) {
  return (
    <ChartPanel
      title="Backlog"
      describe={({ bucketSize }) => `Unfinished tickets at the end of each ${bucketWords[bucketSize]}`}
      query={useQuery(reportQueries.trends(period))}
      isEmpty={({ points }) => points.every(({ backlog }) => backlog === 0)}
      emptyText="No ticket was left unfinished in this period."
      chart={(trends) => (
        <Suspense fallback={<ChartSkeleton />}>
          <StepChart
            trends={trends}
            form="line"
            valueOf={({ backlog }) => backlog}
            label={`Line chart of unfinished tickets, ${trends.points.at(-1)?.backlog ?? 0} at the end.`}
            tooltip={({ backlog }) => ({ value: backlog.toLocaleString('en-GB'), label: 'unfinished' })}
          />
        </Suspense>
      )}
      table={(trends) => (
        <TrendTable
          caption="Unfinished tickets over time"
          trends={trends}
          columns={[
            { header: 'Created', cell: ({ created }) => created.toLocaleString('en-GB') },
            { header: 'Resolved', cell: ({ resolved }) => resolved.toLocaleString('en-GB') },
            { header: 'Backlog', cell: ({ backlog }) => backlog.toLocaleString('en-GB') },
          ]}
        />
      )}
    />
  );
}

export function SlaPanel({ period }: { period: Period }) {
  return (
    <ChartPanel
      title="SLA targets met"
      describe={({ bucketSize }) =>
        `First response and resolution together, by the ${bucketWords[bucketSize]} in which they were decided`
      }
      query={useQuery(reportQueries.trends(period))}
      isEmpty={({ points }) => points.every(({ sla }) => shareOf(sla) === null)}
      emptyText="No SLA target was met or missed in this period."
      chart={(trends) => (
        <Suspense fallback={<ChartSkeleton />}>
          <StepChart
            trends={trends}
            form="bar"
            isPercentage
            valueOf={({ sla }) => shareOf(sla)}
            label="Bar chart of the share of SLA targets that were met."
            tooltip={({ sla }) =>
              shareOf(sla) === null
                ? { value: '', label: 'Nothing was due' }
                : { value: complianceOf(sla), label: `met, ${sla.met} of ${sla.met + sla.missed}` }
            }
          />
        </Suspense>
      )}
      table={(trends) => (
        <TrendTable
          caption="SLA targets over time"
          trends={trends}
          columns={[
            { header: 'Met', cell: ({ sla }) => sla.met.toLocaleString('en-GB') },
            { header: 'Missed', cell: ({ sla }) => sla.missed.toLocaleString('en-GB') },
            { header: 'Share met', cell: ({ sla }) => complianceOf(sla) },
          ]}
        />
      )}
    />
  );
}
