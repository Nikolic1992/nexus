import { useRef } from 'react';

/**
 * Gives the same key for as long as the content is the same. Pressing the button again after a lost
 * answer therefore repeats the request, and does not create a second record.
 */
export function useIdempotencyKey() {
  const last = useRef<{ content: string; key: string }>(undefined);

  return {
    keyFor(body: unknown): string {
      const content = JSON.stringify(body);
      if (last.current?.content !== content) last.current = { content, key: crypto.randomUUID() };
      return last.current.key;
    },
    /** After success, so that saying the same thing once more is a new message. */
    finish() {
      last.current = undefined;
    },
  };
}
