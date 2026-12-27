import { useState } from 'react';

interface State<TRow> {
  scope: string;
  /** Everything that matches the filters, on every page. */
  isAll: boolean;
  rows: ReadonlyMap<string, TRow>;
}

export interface RowSelection<TRow> {
  isAll: boolean;
  count: number;
  /** The rows that were chosen one by one, or a page at a time. Empty when everything is selected. */
  rows: readonly TRow[];
  isSelected: (id: string) => boolean;
  /** Replaces what is selected on the current page. Other pages keep their selection. */
  setPage: (ids: ReadonlySet<string>) => void;
  selectAll: () => void;
  clear: () => void;
}

interface RowSelectionOptions<TRow> {
  /** What the list shows, such as its filters. Another list starts without a selection. */
  scope: string;
  pageRows: readonly TRow[];
  totalCount: number;
  getRowId: (row: TRow) => string;
}

/** Remembers rows, not only their ids, because pages that are no longer loaded cannot be asked. */
export function useRowSelection<TRow>({
  scope,
  pageRows,
  totalCount,
  getRowId,
}: RowSelectionOptions<TRow>): RowSelection<TRow> {
  const empty: State<TRow> = { scope, isAll: false, rows: new Map() };
  const [state, setState] = useState(empty);
  const current = state.scope === scope ? state : empty;
  // A row that is in view is taken as it is shown now. It may have been loaded again since it was chosen.
  const shown = new Map(pageRows.map((row) => [getRowId(row), row]));

  return {
    isAll: current.isAll,
    count: current.isAll ? totalCount : current.rows.size,
    rows: [...current.rows].map(([id, row]) => shown.get(id) ?? row),
    isSelected: (id) => current.isAll || current.rows.has(id),
    setPage: (ids) => {
      // Taking one row away from "everything" leaves the page, because the other pages were never listed.
      const others = [...current.rows].filter(([id]) => !shown.has(id));
      const chosen = [...shown].filter(([id]) => ids.has(id));
      setState({ scope, isAll: false, rows: new Map([...others, ...chosen]) });
    },
    selectAll: () => {
      setState({ scope, isAll: true, rows: new Map() });
    },
    clear: () => {
      setState(empty);
    },
  };
}
