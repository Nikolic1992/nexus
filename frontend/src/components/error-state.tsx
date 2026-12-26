import { TriangleAlertIcon } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { describeError } from '@/lib/api';

interface ErrorStateProps {
  error: unknown;
  onRetry: () => void;
  isRetrying?: boolean;
}

export function ErrorState({ error, onRetry, isRetrying = false }: ErrorStateProps) {
  const { title, detail, traceId } = describeError(error);

  return (
    <div role="alert" className="flex items-start gap-3 rounded-lg border bg-card p-4">
      <TriangleAlertIcon aria-hidden className="mt-0.5 size-4 shrink-0 text-tone-danger-solid" />
      <div className="min-w-0 flex-1">
        <p className="font-medium">{title}</p>
        <p className="mt-0.5 text-sm text-muted-foreground">{detail}</p>
        {traceId && (
          <p className="mt-2 text-xs text-muted-foreground">
            Correlation ID <code className="font-mono text-foreground select-all">{traceId}</code>
          </p>
        )}
      </div>
      <Button variant="outline" size="sm" onClick={onRetry} disabled={isRetrying}>
        {isRetrying ? 'Trying…' : 'Try again'}
      </Button>
    </div>
  );
}
