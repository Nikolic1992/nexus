import type { ReactNode } from 'react';

export interface Series {
  key: string;
  label: string;
  color: string;
}

export function Legend({ items }: { items: readonly (Series & { total?: ReactNode })[] }) {
  return (
    <ul aria-label="Legend" className="flex flex-wrap gap-x-4 gap-y-1 px-4 pb-2 text-sm">
      {items.map(({ key, label, color, total }) => (
        <li key={key} className="flex items-center gap-1.5">
          <span aria-hidden className="h-0.5 w-3.5 rounded-full" style={{ backgroundColor: color }} />
          <span className="text-muted-foreground">{label}</span>
          {total !== undefined && <span className="font-medium tabular-nums">{total}</span>}
        </li>
      ))}
    </ul>
  );
}

export function ChartTooltip({
  title,
  rows,
}: {
  title: string;
  rows: readonly (Series & { value: ReactNode })[];
}) {
  return (
    <div className="rounded-md border bg-popover px-3 py-2 text-xs text-popover-foreground shadow-md">
      <p className="mb-1 text-muted-foreground">{title}</p>
      {rows.map(({ key, label, color, value }) => (
        <p key={key} className="flex items-center gap-1.5">
          <span aria-hidden className="h-0.5 w-3 rounded-full" style={{ backgroundColor: color }} />
          <span className="font-semibold tabular-nums">{value}</span>
          <span className="text-muted-foreground">{label}</span>
        </p>
      ))}
    </div>
  );
}
