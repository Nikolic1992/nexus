import { type UseMutationOptions, useMutation } from '@tanstack/react-query';
import { type ReactNode, useState } from 'react';
import { ConfirmDialog } from '@/components/confirm-dialog';
import { Button } from '@/components/ui/button';
import { DialogFooter } from '@/components/ui/dialog';

type Target = { id: string; version: number };

interface EditorFooterProps {
  onCancel: () => void;
  /** The submit button of the form. */
  children: ReactNode;
  /** Left out for a new record. */
  deletion?: {
    target: Target;
    options: UseMutationOptions<undefined, Error, Target>;
    title: string;
    consequence: string;
    confirmLabel: string;
    onDeleted: () => void;
  };
}

/** Save and Cancel at the end of an editor, and Delete at a distance from them. */
export function EditorFooter({ onCancel, children, deletion }: EditorFooterProps) {
  return (
    <DialogFooter>
      {deletion && <DeleteButton {...deletion} />}
      <Button type="button" variant="outline" size="sm" onClick={onCancel}>
        Cancel
      </Button>
      {children}
    </DialogFooter>
  );
}

function DeleteButton({
  target,
  options,
  title,
  consequence,
  confirmLabel,
  onDeleted,
}: NonNullable<EditorFooterProps['deletion']>) {
  const [isAsking, setIsAsking] = useState(false);
  const remove = useMutation(options);

  return (
    <>
      <Button
        type="button"
        variant="ghost"
        size="sm"
        className="mr-auto text-tone-danger hover:text-tone-danger"
        onClick={() => {
          remove.reset();
          setIsAsking(true);
        }}
      >
        Delete…
      </Button>
      <ConfirmDialog
        open={isAsking}
        onOpenChange={setIsAsking}
        title={title}
        confirmLabel={confirmLabel}
        pendingLabel="Deleting…"
        isPending={remove.isPending}
        error={remove.error}
        onConfirm={() => {
          remove.mutate(target, { onSuccess: onDeleted });
        }}
      >
        {consequence}
      </ConfirmDialog>
    </>
  );
}
