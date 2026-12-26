import { render } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { vi } from 'vitest';
import { Providers } from '@/app/providers';
import { createQueryClient } from '@/app/query-client';
import { createRoutes } from '@/app/routes';
import type { CurrentUser } from '@/features/auth/schemas/auth.schemas';
import { connectSession } from '@/features/auth/session';
import { setAccessToken } from '@/lib/api';

/** Renders the real routes, providers and API client; only the network is replaced. */
export function renderApp(path: string) {
  const queryClient = createQueryClient();
  // A new page load starts without an access token.
  setAccessToken(null);
  connectSession(queryClient);
  const defaults = queryClient.getDefaultOptions();
  queryClient.setDefaultOptions({
    queries: { ...defaults.queries, retryDelay: 0 },
    mutations: { ...defaults.mutations, retryDelay: 0 },
  });
  const router = createMemoryRouter(createRoutes(queryClient), { initialEntries: [path] });

  render(
    <Providers queryClient={queryClient}>
      <RouterProvider router={router} />
    </Providers>,
  );

  return { queryClient, router };
}

export function stubFetch(respond: (url: string, init: RequestInit) => Response | Promise<Response>) {
  const stub = vi.fn((url: string, init: RequestInit) => Promise.resolve().then(() => respond(url, init)));
  vi.stubGlobal('fetch', stub);
  return stub;
}

export const testUser: CurrentUser = {
  id: '0197f3a0-0000-7000-8000-000000000001',
  email: 'ana@nexus.example',
  displayName: 'Ana Marković',
  roles: ['Requester'],
  permissions: ['tickets.read', 'tickets.create'],
};

type Respond = Parameters<typeof stubFetch>[0];

export function sessionResponse(user: CurrentUser = testUser, accessToken = 'token-1') {
  return Response.json({ accessToken, accessTokenExpiresAt: '2027-01-04T09:10:00Z', user });
}

/** The API refusing a request, in its usual shape. */
export function problem(status: number, code: string, title: string, errors?: Record<string, string[]>) {
  return Response.json({ status, code, title, detail: `${title}.`, traceId: 'trace-1', errors }, { status });
}

/** A signed-in browser: restoring the session succeeds, everything else is up to the test. */
export function signedIn(respond: Respond, user: CurrentUser = testUser): Respond {
  return (url, init) => (url === '/api/v1/auth/refresh' ? sessionResponse(user) : respond(url, init));
}

export function signedOut(respond: Respond): Respond {
  return (url, init) =>
    url === '/api/v1/auth/refresh'
      ? problem(401, 'auth.session_ended', 'Your session has ended')
      : respond(url, init);
}
