import type { UseQueryResult } from '@tanstack/react-query';
import { cn } from 'cn';
import { type ReactNode, useId } from 'react';
import { ErrorState } from '@/components/error-state';
import { Skeleton } from '@/components/ui/skeleton';

interface PanelProps {
  title: string;
  description?: ReactNode;
  action?: ReactNode;
  className?: string;
  children: ReactNode;
}

export function Panel({ title, description, action, className, children }: PanelProps) {
  const id = useId();

  return (
    <section
      aria-labelledby={id}
      className={cn('flex min-w-0 flex-col rounded-lg border bg-card', className)}
    >
      <header className="flex min-h-12 items-start justify-between gap-3 px-4 pt-3 pb-2">
        <div className="min-w-0">
          <h3 id={id} className="font-medium">
            {title}
          </h3>
          {description && <p className="text-xs text-muted-foreground">{description}</p>}
        </div>
        {action}
      </header>
      {children}
    </section>
  );
}

interface PanelBodyProps<TData> {
  query: UseQueryResult<TData>;
  loadingLabel: string;
  children: (data: TData) => ReactNode;
}

/** Every panel loads and fails by itself, so one slow or broken report does not take the page with it. */
export function PanelBody<TData>({ query, loadingLabel, children }: PanelBodyProps<TData>) {
  const { data, error, isFetching, isPlaceholderData, refetch } = query;

  if (error) {
    return (
      <div className="px-4 pb-4">
        <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
      </div>
    );
  }

  if (data === undefined) {
    return (
      <div role="status" className="space-y-3 px-4 pt-2 pb-5">
        <span className="sr-only">{loadingLabel}</span>
        <Skeleton className="h-5 w-full" />
        <Skeleton className="h-5 w-4/5" />
        <Skeleton className="h-5 w-3/5" />
        <Skeleton className="h-5 w-2/5" />
      </div>
    );
  }

  return (
    <div
      aria-busy={isPlaceholderData}
      className={cn('flex min-h-0 flex-1 flex-col transition-opacity', isPlaceholderData && 'opacity-60')}
    >
      {children(data)}
    </div>
  );
}

export function PanelEmpty({ children }: { children: ReactNode }) {
  return (
    <p className="grid flex-1 place-items-center px-6 pt-4 pb-8 text-center text-sm text-balance text-muted-foreground">
      {children}
    </p>
  );
}
