import { cn } from 'cn';
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { bucketTick, bucketTitle } from '../buckets';
import type { DashboardTrends } from '../schemas/dashboard.schemas';
import { ChartTooltip, Legend } from './chart-parts';
import { axisStyle, chartArea } from './chart-style';

const series = [
  { key: 'created', label: 'Created', color: 'var(--chart-1)' },
  { key: 'resolved', label: 'Resolved', color: 'var(--chart-2)' },
] as const;

export function CreatedResolvedChart({ trends }: { trends: DashboardTrends }) {
  const total = (key: 'created' | 'resolved') => trends.points.reduce((sum, point) => sum + point[key], 0);
  const find = (startsAt: unknown) => trends.points.find((point) => point.startsAt === startsAt);
  // A line needs two points. The only one of a period that has just begun is shown as dots.
  const isSingle = trends.points.length === 1;

  return (
    <>
      <Legend items={series.map((item) => ({ ...item, total: total(item.key) }))} />
      <div className={cn(chartArea, 'mx-2 mb-3')}>
        <ResponsiveContainer className="absolute inset-0">
          <LineChart
            data={trends.points}
            margin={{ top: 8, right: 12, bottom: 0, left: 0 }}
            aria-label={`Line chart. ${total('created')} tickets created and ${total('resolved')} resolved. Use the arrow keys to read each point, or show the table.`}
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
            <YAxis allowDecimals={false} width={36} {...axisStyle} />
            <Tooltip
              isAnimationActive={false}
              cursor={{ stroke: 'var(--muted-foreground)', strokeWidth: 1 }}
              content={({ active, label }) => {
                const point = active ? find(label) : undefined;
                return (
                  point && (
                    <ChartTooltip
                      title={bucketTitle(point, trends)}
                      rows={series.map((item) => ({ ...item, value: point[item.key] }))}
                    />
                  )
                );
              }}
            />
            {series.map(({ key, label, color }) => (
              <Line
                key={key}
                dataKey={key}
                name={label}
                stroke={color}
                strokeWidth={2}
                strokeLinecap="round"
                strokeLinejoin="round"
                isAnimationActive={false}
                dot={isSingle && { r: 4, fill: color, strokeWidth: 0 }}
                activeDot={{ r: 5, fill: color, stroke: 'var(--card)', strokeWidth: 2 }}
              />
            ))}
          </LineChart>
        </ResponsiveContainer>
      </div>
    </>
  );
}
