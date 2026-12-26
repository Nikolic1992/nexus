import { TriangleAlertIcon } from 'lucide-react';
import { ApiError, describeError } from '@/lib/api';
import { isShownInFields } from './app-form';

/** A failure of the whole submission. Errors that belong to a field appear next to it instead. */
export function FormError({ error }: { error: unknown }) {
  if (!error || isShownInFields(error)) return null;

  const { title, detail, traceId } = describeError(error);

  return (
    <div role="alert" className="flex gap-2.5 rounded-md bg-tone-danger-surface p-3 text-sm text-tone-danger">
      <TriangleAlertIcon aria-hidden className="mt-0.5 size-4 shrink-0" />
      <div className="min-w-0">
        <p className="font-medium">{title}</p>
        <p>{detail}</p>
        {/* Worth quoting only for a fault on the server; a mistyped password needs no support ticket. */}
        {traceId && error instanceof ApiError && error.status >= 500 && (
          <p className="mt-1 text-xs">
            Correlation ID <code className="font-mono select-all">{traceId}</code>
          </p>
        )}
      </div>
    </div>
  );
}
