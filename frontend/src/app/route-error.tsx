import type { ReactNode } from 'react';
import { Link, useRouteError } from 'react-router';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import { ApiError, describeError, NetworkError } from '@/lib/api';

/** For what fails before there is a page, such as restoring the session while the API is down. */
export function RouteError() {
  const { title, detail } = describe(useRouteError());

  return (
    <main className="grid min-h-dvh place-items-center p-6">
      <title>Something went wrong · NEXUS</title>
      <div className="max-w-sm">
        <h1 className="text-2xl font-semibold">{title}</h1>
        <Explanation action={<ReloadButton />}>{detail}</Explanation>
      </div>
    </main>
  );
}

/** For a page that fails to load or to draw. The navigation stays, so that people can go elsewhere. */
export function PageError() {
  const { title, detail } = describe(useRouteError());

  return (
    <Page title={title}>
      <div role="alert">
        <Explanation action={<ReloadButton />}>{detail}</Explanation>
      </div>
    </Page>
  );
}

export function NotFoundPage() {
  return (
    <Page title="Page not found">
      <Explanation
        action={
          <Button asChild size="sm">
            <Link to="/">Go to the start page</Link>
          </Button>
        }
      >
        The address may be mistyped, or the page may have moved.
      </Explanation>
    </Page>
  );
}

function describe(error: unknown): { title: string; detail: string } {
  return error instanceof ApiError || error instanceof NetworkError
    ? describeError(error)
    : {
        title: 'This page failed to load',
        detail: 'Reload to try again. A new version of NEXUS may have been released while this tab was open.',
      };
}

function Explanation({ action, children }: { action: ReactNode; children: ReactNode }) {
  return (
    <>
      <p className="mt-2 max-w-prose text-muted-foreground">{children}</p>
      <div className="mt-5">{action}</div>
    </>
  );
}

function ReloadButton() {
  return (
    <Button
      size="sm"
      onClick={() => {
        window.location.reload();
      }}
    >
      Reload
    </Button>
  );
}
