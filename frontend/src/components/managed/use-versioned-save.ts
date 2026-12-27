import { useMutation, type UseMutationOptions } from '@tanstack/react-query';
import { useState } from 'react';
import { ApiError } from '@/lib/api';

/** What an editor saves: a new record without a version, or a change based on one. */
export interface Save<TBody> {
  base: { id: string; version: number } | undefined;
  body: TBody;
}

/**
 * Saves a record on top of the version the editor was opened with. When somebody else was faster, nothing
 * is saved: their version arrives as "theirs", and the next attempt is a decision to replace it.
 */
export function useVersionedSave<TItem extends { id: string; version: number }, TBody>({
  item,
  options,
  load,
}: {
  /** Undefined for a new record. */
  item: TItem | undefined;
  options: UseMutationOptions<TItem, Error, Save<TBody>>;
  load: (id: string) => Promise<TItem>;
}) {
  const save = useMutation(options);
  const [base, setBase] = useState(item);
  const [theirs, setTheirs] = useState<TItem>();

  /** Rejects with what the form has to show. Resolves with nothing when there was a conflict. */
  async function submit(body: TBody): Promise<TItem | undefined> {
    try {
      const saved = await save.mutateAsync({ base, body });
      // An editor that stays open goes on from here.
      if (base) setBase(saved);
      setTheirs(undefined);
      return saved;
    } catch (error) {
      if (!base || !(error instanceof ApiError && error.code === 'concurrency.conflict')) throw error;
      // It may be gone altogether. Then that is what there is to say.
      const latest = await load(base.id).catch(() => undefined);
      if (!latest) throw error;
      setBase(latest);
      setTheirs(latest);
      save.reset();
      return undefined;
    }
  }

  return {
    submit,
    error: save.error,
    /** The version that a deletion refers to as well. */
    base,
    theirs,
    dismissTheirs: () => {
      setTheirs(undefined);
    },
  };
}
