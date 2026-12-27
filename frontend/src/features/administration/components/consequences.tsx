import type { UseQueryResult } from '@tanstack/react-query';
import { TriangleAlertIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { ErrorState } from '@/components/error-state';

interface ConsequencesProps<TImpact> {
  title: string;
  query: UseQueryResult<TImpact>;
  /** What will happen, one line each. Anything false is left out. */
  children: (impact: TImpact) => readonly (ReactNode | false)[];
}

/**
 * Says what a change will do before it is made, with numbers that the server has just counted. The button
 * below it stays disabled until they are here.
 */
export function Consequences<TImpact>({ title, query, children }: ConsequencesProps<TImpact>) {
  const { data, error, isFetching, refetch } = query;

  if (error) {
    return <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />;
  }

  return (
    <div
      role="status"
      className="flex gap-2.5 rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning"
    >
      <TriangleAlertIcon aria-hidden className="mt-0.5 size-4 shrink-0" />
      <div className="min-w-0">
        <p className="font-medium">{title}</p>
        {data === undefined ? (
          <p>Counting what this affects…</p>
        ) : (
          <ul className="mt-1 list-disc space-y-1 pl-4">
            {children(data)
              .filter(Boolean)
              .map((line, index) => (
                <li key={index}>{line}</li>
              ))}
          </ul>
        )}
      </div>
    </div>
  );
}

/** Why something cannot be done at present, and what to do first. */
export function Blocked({ children }: { children: ReactNode }) {
  return (
    <div role="status" className="rounded-md bg-tone-danger-surface p-3 text-sm text-tone-danger">
      {children}
    </div>
  );
}
