import type { Header, RowData } from '@tanstack/react-table';
import { cn } from 'cn';
import { ArrowDownIcon, ArrowUpIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { ErrorState } from '@/components/error-state';
import { Checkbox } from '@/components/ui/checkbox';
import { Skeleton } from '@/components/ui/skeleton';
import { selectPageId } from './focus-table';
import type { DataTableFeatures, DataTableInstance } from './features';
import type { DataTableModel } from './use-data-table';

/** How wide the first column is at least. Beyond that the table scrolls sideways inside its frame. */
const FIRST_COLUMN = 224;
const SELECT_COLUMN = 44;

interface DataTableProps<TRow extends RowData> {
  model: DataTableModel<TRow>;
  /** Names the table for people who cannot see it. */
  label: string;
  /** The request behind the rows. */
  query: {
    data: unknown;
    error: unknown;
    isFetching: boolean;
    isPlaceholderData: boolean;
    refetch: () => unknown;
  };
  loadingLabel: string;
  /** Takes the place of a table without rows. */
  empty: ReactNode;
  /** What a row is called next to its checkbox, such as a ticket number. */
  rowLabel?: (row: TRow) => string;
  pagination?: ReactNode;
  /** Actions for the selected rows. They stay in view at the bottom while the page scrolls. */
  selectionBar?: ReactNode;
}

/** Every list of NEXUS: headings that sort, columns that can be arranged, rows that can be selected. */
export function DataTable<TRow extends RowData>({
  model,
  label,
  query,
  loadingLabel,
  empty,
  rowLabel,
  pagination,
  selectionBar,
}: DataTableProps<TRow>) {
  const { table, containerRef, selection } = model;
  const { rows } = table.getRowModel();
  const hasControls =
    Boolean(selection) || table.getVisibleLeafColumns().some((column) => column.getCanSort());

  return (
    <div ref={containerRef}>
      {query.error ? (
        <ErrorState error={query.error} onRetry={() => void query.refetch()} isRetrying={query.isFetching} />
      ) : query.data === undefined ? (
        <TableSkeleton label={loadingLabel} />
      ) : rows.length === 0 ? (
        <div role="status" className="rounded-lg border border-dashed px-6 py-14 text-center">
          {empty}
        </div>
      ) : (
        <div
          aria-busy={query.isPlaceholderData}
          className={cn(
            'rounded-lg border bg-card transition-opacity',
            query.isPlaceholderData && 'opacity-60',
          )}
        >
          <div
            className="overflow-x-auto rounded-t-lg outline-none focus-visible:ring-2 focus-visible:ring-ring"
            // A wide table needs something that takes the focus, or the keyboard cannot scroll it sideways.
            {...(!hasControls && { role: 'region', 'aria-label': label, tabIndex: 0 })}
          >
            <Table model={model} label={label} rowLabel={rowLabel} />
          </div>
          {pagination}
        </div>
      )}
      {selection && (selection.count > 0 || selection.isAll) && selectionBar}
    </div>
  );
}

function Table<TRow extends RowData>({
  model: { id, table, selection },
  label,
  rowLabel,
}: Pick<DataTableProps<TRow>, 'model' | 'label' | 'rowLabel'>) {
  const [first, ...others] = table.getVisibleLeafColumns();
  const minWidth =
    others.reduce((sum, column) => sum + column.getSize(), FIRST_COLUMN) + (selection ? SELECT_COLUMN : 0);

  return (
    <table aria-label={label} className="w-full table-fixed text-sm" style={{ minWidth }}>
      <colgroup>
        {selection && <col style={{ width: SELECT_COLUMN }} />}
        {first && <col />}
        {others.map((column) => (
          <col key={column.id} style={{ width: column.getSize() }} />
        ))}
      </colgroup>
      <thead className="border-b text-left text-xs text-muted-foreground">
        {table.getHeaderGroups().map((group) => (
          <tr key={group.id}>
            {selection && (
              <th scope="col" className="p-0">
                <CheckboxTarget label="Select all on this page">
                  <Checkbox
                    id={selectPageId(id)}
                    checked={table.getIsAllPageRowsSelected()}
                    indeterminate={table.getIsSomePageRowsSelected() && !table.getIsAllPageRowsSelected()}
                    onChange={table.getToggleAllPageRowsSelectedHandler()}
                  />
                </CheckboxTarget>
              </th>
            )}
            {group.headers.map((header) => (
              <HeaderCell key={header.id} table={table} header={header} isFirst={header.column === first} />
            ))}
          </tr>
        ))}
      </thead>
      <tbody className="divide-y">
        {table.getRowModel().rows.map((row) => (
          <tr
            key={row.id}
            className={cn(
              'relative hover:bg-muted/60 has-[a:focus-visible]:bg-muted/60',
              row.getIsSelected() && 'bg-accent/60 hover:bg-accent',
            )}
          >
            {selection && (
              <td className="p-0 align-middle">
                <CheckboxTarget label={`Select ${rowLabel?.(row.original) ?? 'row'}`}>
                  <Checkbox checked={row.getIsSelected()} onChange={row.getToggleSelectedHandler()} />
                </CheckboxTarget>
              </td>
            )}
            {row.getVisibleCells().map((cell) => (
              <td
                key={cell.id}
                className={cn(
                  'overflow-hidden px-3 py-2.5 align-middle',
                  cell.column.columnDef.meta?.align === 'end' && 'text-right tabular-nums',
                )}
              >
                <table.FlexRender cell={cell} />
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function HeaderCell<TRow extends RowData>({
  table,
  header,
  isFirst,
}: {
  table: DataTableInstance<TRow>;
  header: Header<DataTableFeatures, TRow>;
  isFirst: boolean;
}) {
  const { column } = header;
  const direction = column.getIsSorted();
  const Icon = direction === 'asc' ? ArrowUpIcon : ArrowDownIcon;
  const isAtEnd = column.columnDef.meta?.align === 'end';

  return (
    <th
      scope="col"
      aria-sort={direction === false ? undefined : direction === 'asc' ? 'ascending' : 'descending'}
      className="group/header relative p-0 font-medium"
    >
      {column.getCanSort() ? (
        <button
          type="button"
          className={cn(
            'group flex h-9 w-full items-center gap-1 px-3 outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset',
            direction !== false && 'text-foreground',
            isAtEnd && 'justify-end',
          )}
          onClick={column.getToggleSortingHandler()}
        >
          <span className="truncate">
            <table.FlexRender header={header} />
          </span>
          <Icon
            aria-hidden
            className={cn(
              'size-3 shrink-0',
              direction === false && 'opacity-0 group-hover:opacity-50 group-focus-visible:opacity-50',
            )}
          />
        </button>
      ) : (
        <span className={cn('flex h-9 items-center px-3', isAtEnd && 'justify-end')}>
          <span className="truncate">
            <table.FlexRender header={header} />
          </span>
        </span>
      )}
      {/* The first column takes what the others leave. The column menu does the same with the keyboard. */}
      {!isFirst && (
        <span
          aria-hidden
          data-testid={`resize-${column.id}`}
          className={cn(
            'absolute inset-y-0 left-0 z-10 w-3 -translate-x-1/2 cursor-col-resize touch-none after:absolute after:inset-y-2 after:left-1/2 after:w-px after:bg-border hover:after:w-0.5 hover:after:bg-primary',
            column.getIsResizing() && 'after:w-0.5 after:bg-primary',
          )}
          onMouseDown={header.getResizeHandler()}
          onTouchStart={header.getResizeHandler()}
        />
      )}
    </th>
  );
}

/** Large enough for a thumb, and above the link that covers the row. */
function CheckboxTarget({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="relative z-10 grid h-11 w-11 cursor-pointer place-items-center in-[thead]:h-9">
      <span className="sr-only">{label}</span>
      {children}
    </label>
  );
}

function TableSkeleton({ label }: { label: string }) {
  return (
    <div role="status" className="divide-y rounded-lg border bg-card">
      <span className="sr-only">{label}</span>
      {Array.from({ length: 8 }, (_, index) => (
        <div key={index} className="flex items-center gap-6 px-3 py-3">
          <div className="flex-1 space-y-2">
            <Skeleton className="h-4 w-2/3" />
            <Skeleton className="h-3 w-24" />
          </div>
          <Skeleton className="hidden h-5 w-24 md:block" />
          <Skeleton className="hidden h-4 w-20 md:block" />
          <Skeleton className="hidden h-4 w-32 md:block" />
        </div>
      ))}
    </div>
  );
}
