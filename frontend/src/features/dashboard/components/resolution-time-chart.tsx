import { cn } from 'cn';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { formatDuration } from '@/lib/format';
import { averageUnit, bucketTick, bucketTitle } from '../buckets';
import type { DashboardTrends } from '../schemas/dashboard.schemas';
import { ChartTooltip } from './chart-parts';
import { axisStyle, chartArea } from './chart-style';

const color = 'var(--chart-2)';

export function ResolutionTimeChart({ trends }: { trends: DashboardTrends }) {
  const unit = averageUnit(trends);
  const find = (startsAt: unknown) => trends.points.find((point) => point.startsAt === startsAt);
  const data = trends.points.map(({ startsAt, averageResolutionMinutes }) => ({
    startsAt,
    amount: averageResolutionMinutes === null ? null : averageResolutionMinutes / unit.minutes,
  }));

  return (
    <div className={cn(chartArea, 'mx-2 mt-2 mb-3')}>
      <ResponsiveContainer className="absolute inset-0">
        <BarChart
          data={data}
          margin={{ top: 8, right: 12, bottom: 0, left: 0 }}
          aria-label={`Bar chart of the average time to resolve, in ${unit.name}. Use the arrow keys to read each bar, or show the table.`}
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
          <YAxis width={36} {...axisStyle} />
          <Tooltip
            isAnimationActive={false}
            cursor={{ fill: 'var(--muted)' }}
            content={({ active, label }) => {
              const point = active ? find(label) : undefined;
              return (
                point && (
                  <ChartTooltip
                    title={bucketTitle(point, trends)}
                    rows={
                      point.averageResolutionMinutes === null
                        ? [{ key: 'none', label: 'Nothing resolved', color, value: '' }]
                        : [
                            {
                              key: 'time',
                              label: `on average, ${point.resolved} resolved`,
                              color,
                              value: formatDuration(point.averageResolutionMinutes),
                            },
                          ]
                    }
                  />
                )
              );
            }}
          />
          <Bar
            dataKey="amount"
            name="Average time to resolve"
            fill={color}
            maxBarSize={24}
            radius={[4, 4, 0, 0]}
            isAnimationActive={false}
          />
        </BarChart>
      </ResponsiveContainer>
    </div>
  );
}
