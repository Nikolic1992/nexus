import { useEffect, useState } from 'react';
import { z } from '@/lib/zod';
import { readPreference, writePreference } from '@/lib/storage';

export const MIN_COLUMN = 80;
export const MAX_COLUMN = 480;

const layoutSchema = z.object({
  /** Only what the reader has decided. The other columns come and go with the room there is. */
  visibility: z.record(z.string(), z.boolean()).catch({}),
  order: z.array(z.string()).catch([]),
  sizing: z.record(z.string(), z.number().min(MIN_COLUMN).max(MAX_COLUMN)).catch({}),
});

export type ColumnLayout = z.infer<typeof layoutSchema>;

export const defaultLayout: ColumnLayout = { visibility: {}, order: [], sizing: {} };

function readLayout(key: string): ColumnLayout {
  try {
    return layoutSchema.parse(JSON.parse(readPreference(key) ?? '{}'));
  } catch {
    return defaultLayout;
  }
}

/**
 * Columns as somebody arranged them, kept in this browser. A phone and a wide screen need different
 * columns, so this does not follow the person from one to the other.
 */
export function useColumnLayout(tableId: string) {
  const key = `nexus.table.${tableId}`;
  const [layout, setLayout] = useState(() => readLayout(key));

  useEffect(() => {
    writePreference(key, JSON.stringify(layout));
  }, [key, layout]);

  return [layout, setLayout] as const;
}

/**
 * All columns, the first one always in front. Columns that the stored order does not know, because they are
 * new, keep the place that the program gave them.
 */
export function orderColumns(columnIds: readonly string[], stored: readonly string[]): string[] {
  const [first, ...others] = columnIds;
  if (first === undefined) return [];
  const known = stored.filter((id) => others.includes(id));
  const ordered = [...new Set(known)];

  others.forEach((id, index) => {
    if (!ordered.includes(id)) ordered.splice(index, 0, id);
  });

  return [first, ...ordered];
}
