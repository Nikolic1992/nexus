import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { format } from 'date-fns';
import { RefreshCwIcon } from 'lucide-react';
import { ErrorState } from '@/components/error-state';
import { Page } from '@/components/layout/page';
import { StatusBadge, type Tone } from '@/components/status-badge';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { systemStatusOptions } from '../queries/system.options';
import type { HealthStatus, SystemStatus } from '../schemas/system.schemas';

const health: Record<HealthStatus, { tone: Tone; label: string; headline: string; summary: string }> = {
  Healthy: {
    tone: 'success',
    label: 'Operational',
    headline: 'All systems operational',
    summary: 'The API and everything it depends on are responding.',
  },
  Degraded: {
    tone: 'warning',
    label: 'Degraded',
    headline: 'Running with reduced performance',
    summary: 'NEXUS is working, but a supporting service is not. Pages may load more slowly.',
  },
  Unhealthy: {
    tone: 'danger',
    label: 'Down',
    headline: 'Service disruption',
    summary: 'A service that NEXUS cannot work without is unavailable.',
  },
};

const components: Record<string, { label: string; description: string }> = {
  database: { label: 'Database', description: 'PostgreSQL. Stores all records.' },
  cache: { label: 'Cache', description: 'Redis. Speeds up frequently read data.' },
};

export function SystemStatusPage() {
  const { data, error, isFetching, refetch } = useQuery(systemStatusOptions());

  return (
    <Page
      title="System status"
      description="Live health of the NEXUS API and the services behind it, checked every 30 seconds."
      actions={
        <Button variant="outline" size="sm" onClick={() => void refetch()} disabled={isFetching}>
          <RefreshCwIcon aria-hidden className={cn(isFetching && 'animate-spin')} />
          Check now
        </Button>
      }
    >
      {/* A failed refresh means the last answer can no longer be trusted, so it is not left on screen. */}
      {error ? (
        <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
      ) : data ? (
        <StatusReport status={data} />
      ) : (
        <StatusSkeleton />
      )}
    </Page>
  );
}

function StatusReport({ status }: { status: SystemStatus }) {
  const overall = health[status.status];

  return (
    <section aria-label="Current status" className="overflow-hidden rounded-lg border bg-card">
      <div className="flex flex-wrap items-start justify-between gap-3 p-4 sm:p-5">
        <div role="status">
          <h2 className="text-lg font-semibold">{overall.headline}</h2>
          <p className="mt-0.5 text-sm text-muted-foreground">{overall.summary}</p>
        </div>
        <StatusBadge tone={overall.tone}>{overall.label}</StatusBadge>
      </div>

      <table className="w-full border-t text-sm">
        <thead className="bg-muted/60 text-left text-xs text-muted-foreground">
          <tr>
            <th scope="col" className="px-4 py-2 font-medium sm:px-5">
              Service
            </th>
            <th scope="col" className="px-4 py-2 text-right font-medium">
              Response
            </th>
            <th scope="col" className="w-36 px-4 py-2 font-medium sm:px-5">
              State
            </th>
          </tr>
        </thead>
        <tbody className="divide-y">
          {status.components.map((component) => {
            const known = components[component.name];
            const state = health[component.status];

            return (
              <tr key={component.name}>
                <th scope="row" className="px-4 py-3 text-left font-normal sm:px-5">
                  <span className="block font-medium">{known?.label ?? component.name}</span>
                  {known && <span className="text-muted-foreground">{known.description}</span>}
                </th>
                <td className="px-4 py-3 text-right whitespace-nowrap text-muted-foreground tabular-nums">
                  {component.durationMs.toFixed(1)} ms
                </td>
                <td className="px-4 py-3 sm:px-5">
                  <StatusBadge tone={state.tone}>{state.label}</StatusBadge>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>

      <footer className="flex flex-wrap justify-between gap-2 border-t bg-muted/60 px-4 py-2.5 text-xs text-muted-foreground tabular-nums sm:px-5">
        <span>
          Last checked{' '}
          <time dateTime={status.checkedAt}>{format(status.checkedAt, 'd MMM yyyy, HH:mm:ss')}</time>
        </span>
        <span>API version {status.version}</span>
      </footer>
    </section>
  );
}

function StatusSkeleton() {
  return (
    <div role="status" className="rounded-lg border bg-card">
      <span className="sr-only">Checking system status</span>
      <div className="space-y-2 p-5">
        <Skeleton className="h-5 w-56" />
        <Skeleton className="h-4 w-80 max-w-full" />
      </div>
      <div className="space-y-4 border-t p-5">
        <Skeleton className="h-9 w-full" />
        <Skeleton className="h-9 w-full" />
      </div>
    </div>
  );
}
