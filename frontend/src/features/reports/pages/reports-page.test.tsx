import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { manager } from '@/test/administration-data';
import { problem, renderApp } from '@/test/render-app';
import { stubTicketApi } from '@/test/ticket-data';

const period = { from: '2027-01-01', to: '2027-01-30', today: '2027-01-30', timeZone: 'Europe/Belgrade' };
const row = {
  group: { id: 'dep-it', name: 'IT Support' },
  department: null,
  created: 31,
  resolved: 24,
  averageResolutionMinutes: 3024,
  firstResponse: { met: 199, missed: 1 },
  resolution: { met: 0, missed: 0 },
  open: 9,
};
const list = (items: unknown[]) => ({ items, page: 1, pageSize: 25, totalCount: items.length });

const routes = {
  'GET /reports/trends': () =>
    Response.json({
      period,
      bucketSize: 'Week',
      points: [
        {
          from: '2027-01-01',
          to: '2027-01-03',
          startsAt: '2026-12-31T23:00:00Z',
          created: 5,
          resolved: 2,
          backlog: 12,
          sla: { met: 3, missed: 1 },
        },
      ],
    }),
  'GET /reports/service': () =>
    Response.json({
      period,
      totals: { ...row, group: null },
      rows: list([row, { ...row, group: null, open: 4 }]),
    }),
  'GET /reports/agents': () => Response.json({ period, rows: list([]) }),
};

describe('Reports', () => {
  it('compare departments, with numbers that lead to their tickets', async () => {
    const api = stubTicketApi(routes, manager);
    renderApp('/reports');

    const table = within(await screen.findByRole('table', { name: 'Comparison by department' }));
    expect(await table.findByText('IT Support')).toBeInTheDocument();
    expect(await screen.findByText(/1 Jan – 30 Jan 2027, Belgrade time/)).toBeInTheDocument();
    const totals = screen.getByLabelText('All together');
    // One target of two hundred was missed, so it is not all of them. Of the other kind nothing was due.
    expect(totals).toHaveTextContent('Response in time99%');
    expect(totals).toHaveTextContent('Resolution in time–');
    expect(api.to('GET /reports/service')[0]?.query.toString()).toBe(
      'range=Last30Days&groupBy=Department&page=1&pageSize=25&sort=-resolved',
    );
  });

  it('show each chart as a table too', async () => {
    stubTicketApi(routes, manager);
    renderApp('/reports');

    const panel = within(await screen.findByRole('region', { name: 'Backlog' }));
    await userEvent.click(await panel.findByRole('button', { name: /table/i }));

    expect(within(panel.getByRole('table')).getByRole('cell', { name: '12' })).toBeInTheDocument();
  });

  it('keep the period while the grouping changes, and begin with the default order', async () => {
    const api = stubTicketApi(routes, manager);
    const { router } = renderApp('/reports?range=7d&sort=name');
    await screen.findByRole('table', { name: 'Comparison by department' });

    await userEvent.click(screen.getByRole('button', { name: 'Agents' }));

    await waitFor(() => {
      expect(api.to('GET /reports/agents').at(-1)?.query.toString()).toBe(
        'range=Last7Days&page=1&pageSize=25&sort=-resolved',
      );
    });
    expect(new URLSearchParams(router.state.location.search).get('range')).toBe('7d');
    expect(new URLSearchParams(router.state.location.search).get('by')).toBe('agent');
  });

  it('explain days that the server refuses once, and lead back', async () => {
    let isRefused = true;
    const refuse = () =>
      isRefused
        ? problem(400, 'validation.failed', 'Not valid', { from: ['This day has not begun yet.'] })
        : undefined;
    stubTicketApi(
      {
        'GET /reports/trends': () => refuse() ?? routes['GET /reports/trends'](),
        'GET /reports/service': () => refuse() ?? routes['GET /reports/service'](),
      },
      manager,
    );
    renderApp('/reports?from=2098-01-01&to=2098-01-31');

    expect(await screen.findByRole('alert')).toHaveTextContent('This day has not begun yet.');
    isRefused = false;
    await userEvent.click(screen.getByRole('button', { name: 'Show the last 30 days' }));

    expect(await screen.findByRole('table', { name: 'Comparison by department' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
