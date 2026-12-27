import type { Person } from '@/features/directory/schemas/directory.schemas';

/** A name that is being written: an @ at the beginning of a word, and up to two words after it. */
const PATTERN = /(?:^|\s)@([\p{L}\p{M}\p{N}'’.-]{0,40}(?: [\p{L}\p{M}\p{N}'’.-]{0,40})?)$/u;

/** What somebody has typed after the @ in front of the cursor, and where that @ is. */
export function mentionAt(text: string, cursor: number): { start: number; search: string } | undefined {
  const search = PATTERN.exec(text.slice(0, cursor))?.[1];
  return search === undefined ? undefined : { start: cursor - search.length - 1, search };
}

/** Those whose name is still in the text. Deleting the name takes the mention back. */
export function mentionedIn(text: string, people: readonly Person[]): string[] {
  return [
    ...new Set(people.filter(({ displayName }) => text.includes(`@${displayName}`)).map(({ id }) => id)),
  ];
}
