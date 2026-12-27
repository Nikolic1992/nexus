import type { Column, RowData } from '@tanstack/react-table';
import { ArrowDownIcon, ArrowUpIcon, Columns3Icon, type LucideIcon, MinusIcon, PlusIcon } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { MAX_COLUMN, MIN_COLUMN } from './column-layout';
import type { DataTableFeatures } from './features';
import type { DataTableModel } from './use-data-table';

const STEP = 24;

/** Shows, hides, moves and resizes columns with nothing but buttons, so that a keyboard is enough. */
export function ColumnMenu<TRow extends RowData>({
  model: { table, isCompact, without, isArranged, resetLayout },
}: {
  model: DataTableModel<TRow>;
}) {
  const [message, setMessage] = useState('');
  // Side by side is the only way in which columns have an order and a width.
  if (isCompact) return null;

  const all = table.getAllLeafColumns();
  const order = all.map(({ id }) => id);
  const offered = all.slice(1).filter(({ id }) => !without.includes(id));

  function move(column: Column<DataTableFeatures, TRow>, by: 1 | -1) {
    const from = offered.indexOf(column);
    const neighbour = offered[from + by];
    if (!neighbour) return;
    const next = order.filter((id) => id !== column.id);
    next.splice(next.indexOf(neighbour.id) + (by === 1 ? 1 : 0), 0, column.id);
    table.setColumnOrder(next);
    setMessage(`${nameOf(column)} is now number ${from + by + 1} of ${offered.length}.`);
  }

  function resize(column: Column<DataTableFeatures, TRow>, by: number) {
    const size = Math.min(Math.max(column.getSize() + by, MIN_COLUMN), MAX_COLUMN);
    table.setColumnSizing((current) => ({ ...current, [column.id]: size }));
    setMessage(`${nameOf(column)} is now ${size} pixels wide.`);
  }

  return (
    <Popover
      onOpenChange={() => {
        setMessage('');
      }}
    >
      <PopoverTrigger asChild>
        <Button variant="outline" size="sm" className="font-normal">
          <Columns3Icon aria-hidden />
          Columns
        </Button>
      </PopoverTrigger>
      <PopoverContent align="end" aria-label="Columns" className="w-80 p-2">
        <ul>
          {offered.map((column, index) => {
            const name = nameOf(column);

            return (
              <li key={column.id} className="flex items-center gap-0.5 rounded-sm pl-2 hover:bg-accent/60">
                <label className="flex h-8 min-w-0 flex-1 cursor-pointer items-center gap-2 text-sm">
                  <Checkbox
                    checked={column.getIsVisible()}
                    onChange={(event) => {
                      column.toggleVisibility(event.target.checked);
                    }}
                  />
                  <span className="truncate">{name}</span>
                </label>
                <Tool
                  icon={MinusIcon}
                  label={`Make ${name} narrower`}
                  disabled={!column.getIsVisible() || column.getSize() <= MIN_COLUMN}
                  onClick={() => {
                    resize(column, -STEP);
                  }}
                />
                <Tool
                  icon={PlusIcon}
                  label={`Make ${name} wider`}
                  disabled={!column.getIsVisible() || column.getSize() >= MAX_COLUMN}
                  onClick={() => {
                    resize(column, STEP);
                  }}
                />
                <Tool
                  icon={ArrowUpIcon}
                  label={`Move ${name} up`}
                  disabled={index === 0}
                  onClick={() => {
                    move(column, -1);
                  }}
                />
                <Tool
                  icon={ArrowDownIcon}
                  label={`Move ${name} down`}
                  disabled={index === offered.length - 1}
                  onClick={() => {
                    move(column, 1);
                  }}
                />
              </li>
            );
          })}
        </ul>
        <div className="mt-1 border-t pt-1">
          <Button
            variant="ghost"
            size="sm"
            className="w-full justify-start px-2 font-normal"
            aria-disabled={!isArranged}
            onClick={() => {
              resetLayout();
              setMessage('The columns are as they were at first.');
            }}
          >
            Reset columns
          </Button>
        </div>
        <p role="status" className="sr-only">
          {message}
        </p>
      </PopoverContent>
    </Popover>
  );
}

/** Stays focusable when it has nothing left to do, or the focus would fall out of the menu at the end. */
function Tool({
  icon: Icon,
  label,
  disabled,
  onClick,
}: {
  icon: LucideIcon;
  label: string;
  disabled: boolean;
  onClick: () => void;
}) {
  return (
    <Button
      variant="ghost"
      size="icon-xs"
      aria-label={label}
      title={label}
      aria-disabled={disabled}
      className="text-muted-foreground aria-disabled:cursor-default aria-disabled:opacity-35"
      onClick={() => {
        if (!disabled) onClick();
      }}
    >
      <Icon aria-hidden />
    </Button>
  );
}

function nameOf<TRow extends RowData>(column: Column<DataTableFeatures, TRow>) {
  return column.columnDef.meta?.label ?? column.id;
}
