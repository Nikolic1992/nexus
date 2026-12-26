import { FormError } from '@/components/form/form-error';
import { ApiError } from '@/lib/api';

/**
 * A command that was refused. After a conflict the ticket has already been loaded again, so the advice
 * is to look at it, not to reload the page.
 */
export function ActionError({ error }: { error: unknown }) {
  if (error instanceof ApiError && error.code === 'concurrency.conflict') {
    return (
      <p role="alert" className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning">
        <span className="font-medium">Someone else changed this ticket first, so nothing was saved.</span> You
        now see the latest version. Check it, then try again if it is still needed.
      </p>
    );
  }

  return <FormError error={error} />;
}
