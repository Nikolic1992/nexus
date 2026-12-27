import { useSelector } from '@tanstack/react-form';
import { useEffect } from 'react';
import { useBlocker } from 'react-router';
import { ConfirmDialog } from '@/components/confirm-dialog';
import { useFormContext } from './form-context';

interface LeaveGuardProps {
  /** What would be lost, such as "Your reply". */
  what: string;
  /** For something that is not part of the form, such as chosen files. */
  hasMore?: boolean;
}

/**
 * Asks before somebody leaves a page with text that they have not sent. Goes inside `form.AppForm`, in forms
 * that are part of a page. A dialog holds little, and closing one is a decision already.
 */
export function LeaveGuard({ what, hasMore = false }: LeaveGuardProps) {
  const form = useFormContext();
  const isUnsaved = useSelector(form.store, (state) => hasUnsaved(state, hasMore));
  // Looks at the form of this moment: what was sent, or deleted, leads to another page before this is drawn again.
  const blocker = useBlocker(
    ({ currentLocation, nextLocation }) =>
      currentLocation.pathname !== nextLocation.pathname && hasUnsaved(form.state, hasMore),
  );

  useEffect(() => {
    if (!isUnsaved) return;

    // For closing the tab or reloading. The browser asks in its own words.
    function warn(event: BeforeUnloadEvent) {
      event.preventDefault();
    }

    window.addEventListener('beforeunload', warn);
    return () => {
      window.removeEventListener('beforeunload', warn);
    };
  }, [isUnsaved]);

  return (
    <ConfirmDialog
      open={blocker.state === 'blocked'}
      onOpenChange={() => blocker.reset?.()}
      title="Leave without saving?"
      confirmLabel="Leave"
      pendingLabel="Leaving…"
      cancelLabel="Stay"
      isPending={blocker.state === 'proceeding'}
      error={null}
      onConfirm={() => blocker.proceed?.()}
    >
      {what} will be lost.
    </ConfirmDialog>
  );
}

function hasUnsaved(state: { isDefaultValue: boolean; isSubmitting: boolean }, hasMore: boolean): boolean {
  return !state.isSubmitting && (hasMore || !state.isDefaultValue);
}
