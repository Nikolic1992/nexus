import { type RowData, type SortingState, useTable } from '@tanstack/react-table';
import { useElementWidth } from '@/lib/use-element-width';
import {
  type ColumnLayout,
  defaultLayout,
  MAX_COLUMN,
  MIN_COLUMN,
  orderColumns,
  useColumnLayout,
} from './column-layout';
import {
  type DataTableColumnMeta,
  type DataTableColumns,
  dataTableFeatures,
  type DataTableInstance,
} from './features';
import type { RowSelection } from './use-row-selection';

/** Below this width a row becomes a block of its own, because columns no longer fit side by side. */
const COMPACT_BELOW = 672;

interface DataTableOptions<TRow extends RowData> {
  /** Names the table among the stored preferences. */
  id: string;
  /** The first column describes the row. It cannot be hidden and takes the room that is left. */
  columns: DataTableColumns<TRow>;
  rows: readonly TRow[];
  getRowId: (row: TRow) => string;
  /** Columns that this reader has no use for. */
  without?: readonly string[];
  /** A column, with a minus sign for the opposite order. All sorting happens on the server. */
  sort?: string;
  onSortChange?: (sort: string) => void;
  selection?: RowSelection<TRow>;
  /** Zero for small tables in dialogs, whose columns fit side by side in any width. */
  compactBelow?: number;
}

export interface DataTableModel<TRow extends RowData> {
  id: string;
  table: DataTableInstance<TRow>;
  containerRef: React.RefObject<HTMLDivElement | null>;
  isCompact: boolean;
  without: readonly string[];
  /** False until the reader has changed something about the columns. */
  isArranged: boolean;
  resetLayout: () => void;
  selection: RowSelection<TRow> | undefined;
}

const none: readonly string[] = [];

export function useDataTable<TRow extends RowData>({
  id,
  columns,
  rows,
  getRowId,
  without = none,
  sort,
  onSortChange,
  selection,
  compactBelow = COMPACT_BELOW,
}: DataTableOptions<TRow>): DataTableModel<TRow> {
  const [layout, setLayout] = useColumnLayout(id);
  const [containerRef, width] = useElementWidth<HTMLDivElement>();
  const isCompact = width !== undefined && width < compactBelow;

  const named = columns.map((column) => {
    // Accessor columns take their id from the key, as the table itself does.
    const columnId = column.id ?? ('accessorKey' in column ? String(column.accessorKey) : '');
    return { id: columnId, meta: column.meta };
  });
  const { visibility, automatic, crowdedOut } = fit(named, layout, without, width, isCompact);
  const order = orderColumns(
    named.map((column) => column.id),
    layout.order,
  );
  const sorting: SortingState = sort ? [{ id: sort.replace(/^-/, ''), desc: sort.startsWith('-') }] : [];
  // Only this page. The selection itself remembers the others.
  const rowSelection: Record<string, true> = Object.fromEntries(
    rows.filter((row) => selection?.isSelected(getRowId(row))).map((row) => [getRowId(row), true]),
  );

  const table = useTable({
    features: dataTableFeatures,
    columns,
    data: rows,
    getRowId,
    meta: { crowdedOut },
    defaultColumn: { size: 140, minSize: MIN_COLUMN, maxSize: MAX_COLUMN },
    manualSorting: true,
    enableSorting: onSortChange !== undefined,
    enableMultiSort: false,
    enableSortingRemoval: false,
    // Otherwise the first row's value decides, and an empty due date would put the latest one first.
    sortDescFirst: false,
    enableRowSelection: selection !== undefined,
    columnResizeMode: 'onChange',
    // Columns are dragged by their left edge, because the first column gives and takes the room there.
    columnResizeDirection: 'rtl',
    state: {
      sorting,
      rowSelection,
      columnVisibility: visibility,
      columnOrder: order,
      columnSizing: layout.sizing,
    },
    onSortingChange: (updater) => {
      const [next] = typeof updater === 'function' ? updater(sorting) : updater;
      if (next) onSortChange?.(`${next.desc ? '-' : ''}${next.id}`);
    },
    onRowSelectionChange: (updater) => {
      const next = typeof updater === 'function' ? updater(rowSelection) : updater;
      selection?.setPage(new Set(Object.keys(next)));
    },
    onColumnVisibilityChange: (updater) => {
      const next = typeof updater === 'function' ? updater(visibility) : updater;
      const changed = Object.entries(next).filter(([columnId, isShown]) => visibility[columnId] !== isShown);
      setLayout((current) => {
        const decided = { ...current.visibility, ...Object.fromEntries(changed) };
        return {
          ...current,
          // Going back to what the column does by itself is no decision: it follows the room again.
          visibility: Object.fromEntries(
            Object.entries(decided).filter(([columnId, isShown]) => automatic[columnId] !== isShown),
          ),
        };
      });
    },
    onColumnOrderChange: (updater) => {
      setLayout((current) => ({
        ...current,
        order: typeof updater === 'function' ? updater(order) : updater,
      }));
    },
    onColumnSizingChange: (updater) => {
      setLayout((current) => {
        const next = typeof updater === 'function' ? updater(current.sizing) : updater;
        return {
          ...current,
          sizing: Object.fromEntries(
            Object.entries(next).map(([columnId, size]) => [
              columnId,
              Math.round(Math.min(Math.max(size, MIN_COLUMN), MAX_COLUMN)),
            ]),
          ),
        };
      });
    },
  });

  return {
    id,
    table,
    containerRef,
    isCompact,
    without,
    isArranged:
      Object.keys(layout.visibility).length + layout.order.length + Object.keys(layout.sizing).length > 0,
    resetLayout: () => {
      setLayout(defaultLayout);
    },
    selection,
  };
}

/** Decides which columns are there: first what the reader wants, then what there is room for. */
function fit(
  columns: readonly { id: string; meta: DataTableColumnMeta | undefined }[],
  layout: ColumnLayout,
  without: readonly string[],
  width: number | undefined,
  isCompact: boolean,
) {
  const visibility: Record<string, boolean> = {};
  const automatic: Record<string, boolean> = {};
  const crowdedOut = new Set<string>();

  columns.forEach(({ id, meta }, index) => {
    if (index === 0) return;
    const decided = layout.visibility[id];
    const isOffered = !without.includes(id);
    const isWanted = isOffered && (decided ?? !meta?.isOptional);
    const fits = width === undefined || width >= (meta?.from ?? 0);
    const hasRoom = !isCompact && (decided === true || fits);
    visibility[id] = isWanted && hasRoom;
    automatic[id] = isOffered && !meta?.isOptional && fits;
    if (isWanted && !hasRoom) crowdedOut.add(id);
  });

  return { visibility, automatic, crowdedOut };
}
