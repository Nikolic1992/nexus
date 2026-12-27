import { XIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button } from '@/components/ui/button';
import { focusTable } from './focus-table';
import type { RowSelection } from './use-row-selection';

interface SelectionBarProps<TRow> {
  tableId: string;
  selection: RowSelection<TRow>;
  /** How many rows this page has, and how many match on all pages. */
  pageCount: number;
  totalCount: number;
  /** The actions. */
  children: ReactNode;
}

/** What is selected, and what can be done with it. */
export function SelectionBar<TRow>({
  tableId,
  selection,
  pageCount,
  totalCount,
  children,
}: SelectionBarProps<TRow>) {
  const count = selection.count.toLocaleString('en-GB');

  return (
    <div
      role="group"
      aria-label="Selection"
      className="sticky bottom-3 z-20 mt-3 flex flex-wrap items-center gap-x-2 gap-y-2 rounded-lg border bg-popover px-3 py-2 text-sm shadow-lg"
    >
      <Button
        variant="ghost"
        size="icon-sm"
        aria-label="Clear selection"
        title="Clear selection"
        onClick={() => {
          focusTable(tableId);
          selection.clear();
        }}
      >
        <XIcon aria-hidden />
      </Button>
      <p role="status" className="font-medium tabular-nums">
        {selection.isAll ? `All ${count} selected` : `${count} selected`}
      </p>
      {!selection.isAll && totalCount > pageCount && selection.count < totalCount && (
        <Button variant="link" size="sm" className="px-0" onClick={selection.selectAll}>
          Select all {totalCount.toLocaleString('en-GB')} that match
        </Button>
      )}
      <div className="ml-auto flex flex-wrap items-center gap-2">{children}</div>
    </div>
  );
}
