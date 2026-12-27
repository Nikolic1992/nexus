import { useEffect, useRef } from 'react';
import { Button } from '@/components/ui/button';

/** Two administrators edited the same record. Saving again is allowed, but now knowingly. */
export function ConflictNotice({ onTakeTheirs }: { onTakeTheirs: () => void }) {
  const notice = useRef<HTMLDivElement>(null);

  // The dialog may be scrolled down to the button that was just pressed.
  useEffect(() => {
    notice.current?.focus();
  }, []);

  return (
    <div
      ref={notice}
      role="alert"
      tabIndex={-1}
      className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning outline-none"
    >
      <p className="font-medium">Someone else saved changes while you were editing.</p>
      <p>Nothing of yours has been saved yet, and it is still here. Saving now replaces their version.</p>
      <Button
        type="button"
        variant="outline"
        size="xs"
        className="mt-2 text-foreground"
        onClick={onTakeTheirs}
      >
        Show their version instead
      </Button>
    </div>
  );
}
