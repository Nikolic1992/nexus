export function selectPageId(tableId: string) {
  return `select-page-${tableId}`;
}

/** For when the actions for a selection disappear together with the selection, and the focus with them. */
export function focusTable(tableId: string) {
  (document.getElementById(selectPageId(tableId)) ?? document.getElementById('main'))?.focus();
}
