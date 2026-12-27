import { cn } from 'cn';
import {
  Bar,
  CartesianGrid,
  ComposedChart,
  Line,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { bucketTick, bucketTitle } from '@/features/dashboard/buckets';
import { ChartTooltip } from '@/features/dashboard/components/chart-parts';
import { axisStyle, chartArea } from '@/features/dashboard/components/chart-style';
import type { TrendReport } from '../schemas/report.schemas';

type Point = TrendReport['points'][number];

const color = 'var(--chart-1)';

interface StepChartProps {
  trends: TrendReport;
  /** A line for what exists at a moment, bars for what happened in a step. */
  form: 'line' | 'bar';
  /** Null where there is nothing to show, which leaves a gap. */
  valueOf: (point: Point) => number | null;
  /** Read out in place of the chart. */
  label: string;
  tooltip: (point: Point) => { value: string; label: string };
  isPercentage?: boolean;
}

/** One number over time. With a single series the heading says what it is, so there is no legend. */
export function StepChart({ trends, form, valueOf, label, tooltip, isPercentage = false }: StepChartProps) {
  const find = (startsAt: unknown) => trends.points.find((point) => point.startsAt === startsAt);
  const data = trends.points.map((point) => ({ startsAt: point.startsAt, value: valueOf(point) }));

  return (
    <div className={cn(chartArea, 'mx-2 mt-2 mb-3')}>
      <ResponsiveContainer className="absolute inset-0">
        <ComposedChart
          data={data}
          margin={{ top: 8, right: 12, bottom: 0, left: 0 }}
          aria-label={`${label} Use the arrow keys to read each step, or show the table.`}
        >
          <CartesianGrid vertical={false} stroke="var(--border)" />
          <XAxis
            dataKey="startsAt"
            tickFormatter={(startsAt) => {
              const point = find(startsAt);
              return point ? bucketTick(point, trends) : '';
            }}
            minTickGap={28}
            tickMargin={8}
            {...axisStyle}
          />
          <YAxis
            allowDecimals={false}
            width={isPercentage ? 44 : 36}
            {...(isPercentage && {
              domain: [0, 100],
              ticks: [0, 25, 50, 75, 100],
              tickFormatter: (value: number) => `${value}%`,
            })}
            {...axisStyle}
          />
          <Tooltip
            isAnimationActive={false}
            cursor={
              form === 'bar'
                ? { fill: 'var(--muted)' }
                : { stroke: 'var(--muted-foreground)', strokeWidth: 1 }
            }
            content={({ active, label: startsAt }) => {
              const point = active ? find(startsAt) : undefined;
              return (
                point && (
                  <ChartTooltip
                    title={bucketTitle(point, trends)}
                    rows={[{ key: 'value', color, ...tooltip(point) }]}
                  />
                )
              );
            }}
          />
          {form === 'bar' ? (
            <Bar
              dataKey="value"
              fill={color}
              maxBarSize={24}
              radius={[4, 4, 0, 0]}
              isAnimationActive={false}
            />
          ) : (
            <Line
              dataKey="value"
              stroke={color}
              strokeWidth={2}
              strokeLinecap="round"
              strokeLinejoin="round"
              isAnimationActive={false}
              // A line needs two points. The only one of a period that has just begun is shown as a dot.
              dot={trends.points.length === 1 && { r: 4, fill: color, strokeWidth: 0 }}
              activeDot={{ r: 5, fill: color, stroke: 'var(--card)', strokeWidth: 2 }}
            />
          )}
        </ComposedChart>
      </ResponsiveContainer>
    </div>
  );
}
