import { isRouteErrorResponse, Link, useRouteError } from 'react-router';
import { Button } from '@/components/ui/button';
import { ApiError, describeError, NetworkError } from '@/lib/api';

/** Catches rendering errors, failed page downloads and unknown addresses. */
export function RouteError() {
  const error = useRouteError();
  const notFound = isRouteErrorResponse(error) && error.status === 404;
  // Restoring the session happens before any page exists, so an outage at start-up ends up here.
  const failure =
    error instanceof ApiError || error instanceof NetworkError
      ? describeError(error)
      : {
          title: 'This page failed to load',
          detail:
            'Reload to try again. A new version of NEXUS may have been released while this tab was open.',
        };

  return (
    <main className="grid min-h-dvh place-items-center p-6">
      <title>{notFound ? 'Page not found · NEXUS' : 'Something went wrong · NEXUS'}</title>
      <div className="max-w-sm">
        <h1 className="text-2xl font-semibold">{notFound ? 'Page not found' : failure.title}</h1>
        <p className="mt-2 text-muted-foreground">
          {notFound ? 'The address may be mistyped, or the page may have moved.' : failure.detail}
        </p>
        <div className="mt-5">
          {notFound ? (
            <Button asChild size="sm">
              <Link to="/">Go to the start page</Link>
            </Button>
          ) : (
            <Button
              size="sm"
              onClick={() => {
                window.location.reload();
              }}
            >
              Reload
            </Button>
          )}
        </div>
      </div>
    </main>
  );
}
