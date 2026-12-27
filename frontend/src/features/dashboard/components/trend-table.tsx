import { cn } from 'cn';
import type { ReactNode } from 'react';
import { Skeleton } from '@/components/ui/skeleton';
import { type Axis, bucketTitle, bucketWords, type Step } from '../buckets';
import { chartArea } from './chart-style';

/** The numbers of a chart, step by step. */
export function TrendTable<TPoint extends Step>({
  caption,
  trends,
  columns,
}: {
  caption: string;
  trends: Axis & { points: readonly TPoint[] };
  columns: readonly { header: string; cell: (point: TPoint) => ReactNode }[];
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

/** Holds the place of a chart while its library loads. */
export function ChartSkeleton() {
  return (
    <div className={cn(chartArea, 'mx-4 mb-4')}>
      <Skeleton className="absolute inset-0" />
    </div>
  );
}
