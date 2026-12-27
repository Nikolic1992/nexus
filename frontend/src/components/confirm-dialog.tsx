import { AlertDialog } from 'radix-ui';
import type { ReactNode } from 'react';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { useFocusReturn } from '@/components/ui/use-focus-return';

interface ConfirmDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  children: ReactNode;
  confirmLabel: string;
  cancelLabel?: string;
  pendingLabel: string;
  isPending: boolean;
  error: unknown;
  onConfirm: () => void;
}

/** Asks before something that cannot be undone. It stays open until the action has succeeded. */
export function ConfirmDialog({
  open,
  onOpenChange,
  title,
  children,
  confirmLabel,
  cancelLabel = 'Cancel',
  pendingLabel,
  isPending,
  error,
  onConfirm,
}: ConfirmDialogProps) {
  const { remember, restore } = useFocusReturn();

  return (
    <AlertDialog.Root open={open} onOpenChange={onOpenChange}>
      <AlertDialog.Portal>
        <AlertDialog.Overlay className="fixed inset-0 z-50 animate-in bg-black/50 fade-in-0" />
        <AlertDialog.Content
          className="fixed top-1/2 left-1/2 z-50 max-h-[92dvh] w-[calc(100%-2rem)] max-w-md -translate-1/2 animate-in space-y-4 overflow-y-auto rounded-xl border bg-background p-6 shadow-lg fade-in-0 outline-none"
          onOpenAutoFocus={remember}
          onCloseAutoFocus={restore}
        >
          <AlertDialog.Title className="text-lg font-semibold">{title}</AlertDialog.Title>
          <AlertDialog.Description className="text-muted-foreground">{children}</AlertDialog.Description>
          <FormError error={error} />
          <div className="flex justify-end gap-2">
            <AlertDialog.Cancel asChild>
              <Button variant="outline" size="sm">
                {cancelLabel}
              </Button>
            </AlertDialog.Cancel>
            <Button variant="destructive" size="sm" disabled={isPending} onClick={onConfirm}>
              {isPending ? pendingLabel : confirmLabel}
            </Button>
          </div>
        </AlertDialog.Content>
      </AlertDialog.Portal>
    </AlertDialog.Root>
  );
}
