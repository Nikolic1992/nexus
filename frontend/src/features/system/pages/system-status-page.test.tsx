import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { renderApp, signedIn, stubFetch } from '@/test/render-app';
import type { HealthStatus } from '../schemas/system.schemas';

function statusBody(status: HealthStatus, cache: HealthStatus = status) {
  return {
    status,
    version: '1.4.2',
    checkedAt: '2027-01-04T09:00:00.1234567+00:00',
    components: [
      { name: 'database', status: 'Healthy', durationMs: 1.25 },
      { name: 'cache', status: cache, durationMs: 0.4 },
    ],
  };
}

describe('System status page', () => {
  it('is where the start address leads, and makes one request for route loader and page together', async () => {
    const fetchStub = stubFetch(signedIn(() => Response.json(statusBody('Healthy'))));

    const { router } = renderApp('/');

    expect(await screen.findByRole('heading', { name: 'All systems operational' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/system/status');
    expect(fetchStub.mock.calls.filter(([url]) => url.endsWith('/system/status'))).toHaveLength(1);
    expect(screen.getByText('API version 1.4.2')).toBeInTheDocument();
  });

  it('shows which service is degraded', async () => {
    stubFetch(signedIn(() => Response.json(statusBody('Degraded'))));

    renderApp('/system/status');

    const cache = await screen.findByRole('row', { name: /cache/i });
    expect(within(cache).getByText('Degraded')).toBeInTheDocument();
    expect(
      within(screen.getByRole('row', { name: /database/i })).getByText('Operational'),
    ).toBeInTheDocument();
  });

  it('announces loading while the first check runs', async () => {
    stubFetch(signedIn(() => new Promise<Response>(() => undefined)));

    renderApp('/system/status');

    expect(await screen.findByText('Checking system status')).toBeInTheDocument();
  });

  it('explains a failure with its correlation ID and recovers on retry', async () => {
    let healthy = false;
    stubFetch(
      signedIn(() =>
        healthy
          ? Response.json(statusBody('Healthy'))
          : Response.json(
              { title: 'Outage', code: 'server.unexpected', traceId: 'trace-9' },
              { status: 500 },
            ),
      ),
    );

    renderApp('/system/status');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Outage');
    expect(alert).toHaveTextContent('trace-9');

    healthy = true;
    await userEvent.click(within(alert).getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: 'All systems operational' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
