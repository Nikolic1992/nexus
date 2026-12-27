/** At least this high, dates included, and as high as its panel where that is taller. */
export const chartArea = 'relative min-h-64 flex-1';

export const axisStyle = {
  tick: { fill: 'var(--muted-foreground)', fontSize: 12 },
  tickLine: false,
  axisLine: false,
} as const;
