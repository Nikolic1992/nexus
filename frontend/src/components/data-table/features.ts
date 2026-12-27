import {
  columnOrderingFeature,
  columnResizingFeature,
  columnSizingFeature,
  columnVisibilityFeature,
  createColumnHelper,
  metaHelper,
  type ReactTable,
  type RowData,
  rowSelectionFeature,
  rowSortingFeature,
  type TableOptions,
  tableFeatures,
} from '@tanstack/react-table';

export interface DataTableColumnMeta {
  /** The name in the heading and in the column menu. */
  label: string;
  /**
   * The width of the table, in pixels, from which the column has room. Below it the column gives way,
   * unless its reader has asked for it. The first column has no limit and is always there.
   */
  from?: number;
  /** Shown only to those who choose it. */
  isOptional?: boolean;
  align?: 'end';
}

export interface DataTableMeta {
  /** Columns that gave way to a lack of room. The first column shows what matters from them. */
  crowdedOut: ReadonlySet<string>;
}

export const dataTableFeatures = tableFeatures({
  rowSortingFeature,
  rowSelectionFeature,
  columnVisibilityFeature,
  columnOrderingFeature,
  columnSizingFeature,
  columnResizingFeature,
  columnMeta: metaHelper<DataTableColumnMeta>(),
  tableMeta: metaHelper<DataTableMeta>(),
});

export type DataTableFeatures = typeof dataTableFeatures;
export type DataTableColumns<TRow extends RowData> = TableOptions<DataTableFeatures, TRow>['columns'];
export type DataTableInstance<TRow extends RowData> = ReactTable<DataTableFeatures, TRow>;

export function dataTableColumns<TRow extends RowData>() {
  return createColumnHelper<DataTableFeatures, TRow>();
}
