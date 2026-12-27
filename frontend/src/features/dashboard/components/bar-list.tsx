import { cn } from 'cn';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';
import { type ListSearch, ticketListPath } from '@/features/tickets/list-search';

export interface BarItem {
  key: string;
  label: ReactNode;
  /** The label as plain text, for the tooltip. */
  name: string;
  count: number;
  search: Partial<ListSearch>;
}

/**
 * Horizontal bars with their numbers written out. It is an ordinary list of links, so it needs no legend
 * and no separate table.
 */
export function BarList({ items, total }: { items: readonly BarItem[]; total: number }) {
  const largest = Math.max(...items.map(({ count }) => count), 1);

  return (
    <ul className="px-2 pb-3">
      {items.map((item) => (
        <li key={item.key}>
          <Row item={item} total={total} largest={largest} />
        </li>
      ))}
    </ul>
  );
}

const rowClass =
  'grid h-8 grid-cols-[minmax(0,9.75rem)_minmax(0,1fr)_2.5rem_2.75rem] items-center gap-2 rounded-md px-2 text-sm';

function Row({ item, total, largest }: { item: BarItem; total: number; largest: number }) {
  const share = total === 0 ? 0 : Math.round((item.count / total) * 100);
  const content = (
    <>
      <span className="truncate">{item.label}</span>
      <span aria-hidden>
        <span
          className="block h-2 rounded-r-sm bg-chart-1"
          style={{ width: `${(item.count / largest) * 100}%` }}
        />
      </span>
      <span className={cn('text-right tabular-nums', item.count > 0 && 'font-medium')}>
        {item.count.toLocaleString('en-GB')}
      </span>
      <span className="text-right text-xs text-muted-foreground tabular-nums">{share}%</span>
    </>
  );

  if (item.count === 0) return <div className={cn(rowClass, 'text-muted-foreground')}>{content}</div>;

  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <Link
          to={ticketListPath(item.search)}
          className={cn(
            rowClass,
            'outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset',
          )}
        >
          {content}
        </Link>
      </TooltipTrigger>
      <TooltipContent>
        {item.name}: {item.count.toLocaleString('en-GB')} of {total.toLocaleString('en-GB')} tickets
      </TooltipContent>
    </Tooltip>
  );
}
