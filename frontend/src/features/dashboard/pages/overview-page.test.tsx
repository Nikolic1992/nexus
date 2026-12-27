import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { CurrentUser } from '@/features/auth/schemas/auth.schemas';
import { breakdowns, dashboardRoutes, summary, trends } from '@/test/dashboard-data';
import { problem, renderApp, testUser } from '@/test/render-app';
import { clock } from '@/test/sla-data';
import { agent, listItem, page, stubTicketApi } from '@/test/ticket-data';

const manager: CurrentUser = {
  ...agent,
  roles: ['Manager'],
  permissions: [...agent.permissions, 'reports.read'],
};

const unfinished =
  'status=New&status=Open&status=Reopened&status=InProgress&status=PendingCustomer&status=PendingInternal';

const panel = (name: string) => screen.findByRole('region', { name });
const linkIn = (element: HTMLElement, name: string | RegExp) => within(element).getByRole('link', { name });

describe('Overview', () => {
  it('is the start page, and every figure leads to the tickets it counts', async () => {
    const api = stubTicketApi(dashboardRoutes, manager);
    const { router } = renderApp('/');

    const total = await screen.findByRole('link', { name: /^Total tickets/ });
    expect(router.state.location.pathname).toBe('/');
    expect(total).toHaveTextContent('Total tickets31Up from 12 in the previous 30 days');
    expect(total).toHaveAttribute('href', '/tickets?createdFrom=2027-01-01&createdTo=2027-01-30');

    const resolved = screen.getByRole('link', { name: /^Resolved.*Down from 9/ });
    expect(resolved).toHaveAttribute('href', '/tickets?resolvedFrom=2027-01-01&resolvedTo=2027-01-30');
    expect(screen.getByRole('link', { name: /^Average time to resolve/ })).toHaveTextContent('2.1 days');

    expect(screen.getByRole('link', { name: /^Open\s?25/ })).toHaveAttribute(
      'href',
      `/tickets?${unfinished}`,
    );
    expect(screen.getByRole('link', { name: /^Unassigned\s?7/ })).toHaveAttribute(
      'href',
      `/tickets?${unfinished}&assignee=none`,
    );
    expect(screen.getByRole('link', { name: /^Overdue\s?2/ })).toHaveAttribute(
      'href',
      '/tickets?overdue=true',
    );
    expect(screen.getByText('1 Jan – 30 Jan 2027, Belgrade time')).toBeInTheDocument();

    // The route starts these requests and the page uses the same ones.
    expect(api.to('GET /dashboard/summary')).toHaveLength(1);
    expect(api.to('GET /dashboard/summary')[0]?.query.toString()).toBe('range=Last30Days');
  });

  it('measures the SLA: how much was kept, what is late now, and what comes next', async () => {
    const api = stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /tickets': ({ query }) =>
          page([listItem({ sla: query.get('sla') === 'Breached' ? clock(-180) : clock(80) })], 3),
      },
      manager,
    );
    renderApp('/');

    const compliance = (await screen.findByText('SLA compliance')).closest('li');
    await waitFor(() => {
      expect(compliance).toHaveTextContent('84%42 of 50 targets met, 90% in the previous 30 days');
    });
    // No list shows exactly these tickets, so there is nothing to open.
    expect(compliance?.querySelector('a')).toBeNull();
    expect(screen.getByRole('link', { name: /^SLA breached\s?3/ })).toHaveAttribute(
      'href',
      '/tickets?sla=Breached',
    );

    const breaches = await panel('SLA breaches');
    expect(await within(breaches).findByText(/late$/)).toBeInTheDocument();
    expect(linkIn(breaches, /^View all 3/)).toHaveAttribute('href', '/tickets?sla=Breached&sort=slaDueAt');
    expect(await within(await panel('Next SLA deadlines')).findByText('1 h 20 min left')).toBeInTheDocument();
    expect(api.to('GET /tickets').map(({ query }) => query.toString())).toContain(
      'page=1&pageSize=5&sort=slaDueAt&sla=AtRisk&sla=OnTrack',
    );
  });

  it('does not round a missed target up to 100%, and invents no percentage without targets', async () => {
    let current = { met: 999, missed: 1 };
    stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/summary': () =>
          Response.json({ ...summary, slaCompliance: { current, previous: { met: 0, missed: 0 } } }),
      },
      manager,
    );
    const { queryClient } = renderApp('/');
    const tile = (await screen.findByText('SLA compliance')).closest('li');
    await waitFor(() => {
      expect(tile).toHaveTextContent('99%999 of 1,000 targets met');
    });

    current = { met: 0, missed: 0 };
    await queryClient.invalidateQueries();
    await waitFor(() => {
      expect(tile).toHaveTextContent('–No target was due');
    });
  });

  it('splits the tickets of the period, with a link for every part', async () => {
    stubTicketApi(dashboardRoutes, manager);
    renderApp('/');

    const status = await panel('By status');
    expect(await within(status).findByRole('link', { name: /^New/ })).toHaveAttribute(
      'href',
      '/tickets?status=New&createdFrom=2027-01-01&createdTo=2027-01-30',
    );
    expect(linkIn(status, /^New/)).toHaveTextContent('New2374%');
    // Shown, so that nobody wonders whether it was forgotten, but there is nothing to open.
    expect(within(status).getByText('Closed')).toBeInTheDocument();
    expect(within(status).queryByRole('link', { name: /Closed/ })).not.toBeInTheDocument();
    expect(linkIn(await panel('By department'), /IT Support/)).toHaveAttribute(
      'href',
      '/tickets?departmentId=dep-it&createdFrom=2027-01-01&createdTo=2027-01-30',
    );
  });

  it('shows each chart as a table too', async () => {
    stubTicketApi(dashboardRoutes, manager);
    renderApp('/');

    await userEvent.click(
      await screen.findByRole('button', { name: 'Show Created and resolved as a table' }),
    );
    const created = await screen.findByRole('table', { name: 'Created and resolved tickets' });
    expect(within(created).getByRole('row', { name: /^30 Jan 2027/ })).toHaveTextContent('30 Jan 2027278');
    expect(linkIn(created, '8 resolved, 30 Jan 2027')).toHaveAttribute(
      'href',
      '/tickets?resolvedFrom=2027-01-30&resolvedTo=2027-01-30',
    );

    await userEvent.click(screen.getByRole('button', { name: 'Show Time to resolve as a table' }));
    const time = screen.getByRole('table', { name: 'Average time to resolve' });
    expect(within(time).getByRole('row', { name: /^30 Jan 2027/ })).toHaveTextContent('2.1 days');
    expect(within(time).getByRole('row', { name: /^29 Jan 2027/ })).toHaveTextContent('–0');

    await userEvent.click(screen.getByRole('button', { name: 'Show Time to resolve as a chart' }));
    expect(screen.queryByRole('table', { name: 'Average time to resolve' })).not.toBeInTheDocument();
  });

  it('names both hours when the clocks go back, in the time of the organisation', async () => {
    const day = '2026-10-25';
    const hour = (startsAt: string) => ({
      from: day,
      to: day,
      startsAt,
      created: 1,
      resolved: 0,
      averageResolutionMinutes: null,
    });
    stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/trends': () =>
          Response.json({
            ...trends,
            bucketSize: 'Hour',
            points: [
              hour('2026-10-24T23:00:00Z'),
              hour('2026-10-25T00:00:00Z'),
              hour('2026-10-25T01:00:00Z'),
              hour('2026-10-25T02:00:00Z'),
            ],
          }),
      },
      manager,
    );
    renderApp(`/?from=${day}&to=${day}`);

    await userEvent.click(
      await screen.findByRole('button', { name: 'Show Created and resolved as a table' }),
    );
    const table = await screen.findByRole('table', { name: 'Created and resolved tickets' });
    expect(
      within(table)
        .getAllByRole('rowheader')
        .map((cell) => cell.textContent),
    ).toEqual(['25 Oct 2026, 01:00', '25 Oct 2026, 02:00', '25 Oct 2026, 02:00', '25 Oct 2026, 03:00']);
    // The list cannot filter by hour.
    expect(within(table).queryByRole('link')).not.toBeInTheDocument();
  });

  it('keeps the period in the address, and the previous figures on screen until the new ones arrive', async () => {
    let answer: () => void = () => undefined;
    const api = stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/summary': ({ query }) =>
          query.get('range') === 'Last30Days'
            ? Response.json(summary)
            : new Promise((resolve) => {
                answer = () => {
                  resolve(Response.json({ ...summary, open: 26 }));
                };
              }),
      },
      manager,
    );
    const { router } = renderApp('/');
    await screen.findByRole('link', { name: /^Open\s?25/ });

    await userEvent.click(screen.getByRole('button', { name: '7 days' }));
    await waitFor(() => {
      expect(api.to('GET /dashboard/summary')).toHaveLength(2);
    });
    expect(router.state.location.search).toBe('?range=7d');
    // The route asks for the figures before the page has been drawn again.
    await waitFor(() => {
      expect(screen.getByRole('button', { name: '7 days' })).toHaveAttribute('aria-pressed', 'true');
    });
    expect(screen.getByRole('link', { name: /^Open\s?25/ }).closest('[aria-busy=true]')).not.toBeNull();

    answer();
    expect(await screen.findByRole('link', { name: /^Open\s?26/ })).toBeInTheDocument();
    for (const report of ['summary', 'trends', 'breakdowns', 'performance']) {
      expect(api.to(`GET /dashboard/${report}`).at(-1)?.query.toString()).toBe('range=Last7Days');
    }

    await router.navigate(-1);
    await waitFor(() => {
      expect(screen.getByRole('button', { name: '30 days' })).toHaveAttribute('aria-pressed', 'true');
    });
  });

  it('checks a custom period before it asks for it', async () => {
    const api = stubTicketApi(dashboardRoutes, manager);
    const { router } = renderApp('/');
    await screen.findByRole('link', { name: /^Total tickets/ });

    await userEvent.click(screen.getByRole('button', { name: 'Custom' }));
    const first = await screen.findByLabelText('First day');
    const last = screen.getByLabelText('Last day');
    expect(first).toHaveValue('2027-01-01');

    const submit = async (from: string, to: string) => {
      fireEvent.change(first, { target: { value: from } });
      fireEvent.change(last, { target: { value: to } });
      await userEvent.click(screen.getByRole('button', { name: 'Show period' }));
    };

    await submit('', '2027-01-20');
    expect(await screen.findByText('Choose the first day.')).toBeInTheDocument();
    await submit('2027-01-20', '2027-01-10');
    expect(await screen.findByText('The last day must not be before the first.')).toBeInTheDocument();
    // The message stays, and the button where it is, until the click is complete.
    const button = screen.getByRole('button', { name: 'Show period' });
    await userEvent.pointer({ keys: '[MouseLeft>]', target: button });
    expect(screen.getByText('The last day must not be before the first.')).toBeInTheDocument();
    await userEvent.pointer({ keys: '[/MouseLeft]', target: button });
    expect(await screen.findByText('The last day must not be before the first.')).toBeInTheDocument();
    await submit('2025-01-01', '2027-01-10');
    expect(await screen.findByText('Choose 366 days or fewer.')).toBeInTheDocument();
    // Today according to the organisation, not to this computer.
    await submit('2027-01-20', '2027-01-31');
    expect(await screen.findByText('Choose a day that is not in the future.')).toBeInTheDocument();
    expect(api.to('GET /dashboard/summary')).toHaveLength(1);

    await submit('2027-01-10', '2027-01-20');
    await waitFor(() => {
      expect(router.state.location.search).toBe('?from=2027-01-10&to=2027-01-20');
    });
    expect(await screen.findByRole('button', { name: '10 Jan – 20 Jan 2027' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    await waitFor(() => {
      expect(api.to('GET /dashboard/summary').at(-1)?.query.toString()).toBe(
        'range=Custom&from=2027-01-10&to=2027-01-20',
      );
    });
  });

  it('explains days that the server refuses once, and offers a way back', async () => {
    const refuse = () =>
      problem(400, 'validation.failed', 'Some values are not valid', {
        to: ['Choose a day that is not in the future.'],
      });
    stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/summary': ({ query }) =>
          query.get('range') === 'Custom' ? refuse() : Response.json(summary),
        'GET /dashboard/trends': refuse,
        'GET /dashboard/breakdowns': refuse,
        'GET /dashboard/performance': refuse,
      },
      manager,
    );
    renderApp('/?from=2098-01-01&to=2098-01-05');

    expect(await screen.findByRole('alert')).toHaveTextContent('Choose a day that is not in the future.');
    expect(await panel('Team workload')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Show the last 30 days' }));
    expect(await screen.findByRole('link', { name: /^Total tickets/ })).toBeInTheDocument();
  });

  it('lets one report fail without the others, and tries it again', async () => {
    let attempts = 0;
    stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/workload': () =>
          ++attempts === 1
            ? problem(403, 'forbidden', 'You may not see this')
            : dashboardRoutes['GET /dashboard/workload'](),
      },
      manager,
    );
    renderApp('/');

    const workload = await panel('Team workload');
    expect(await within(workload).findByRole('alert')).toHaveTextContent('You may not see this');
    expect(await screen.findByRole('link', { name: /^Total tickets/ })).toBeInTheDocument();

    await userEvent.click(within(workload).getByRole('button', { name: 'Try again' }));
    expect(await within(workload).findByText('Service Desk')).toBeInTheDocument();
  });

  it('shows a manager the teams and agents of their departments', async () => {
    stubTicketApi(dashboardRoutes, manager);
    renderApp('/');

    const workload = await panel('Team workload');
    expect(await within(workload).findByRole('link', { name: '2 overdue in Service Desk' })).toHaveAttribute(
      'href',
      '/tickets?teamId=team-desk&overdue=true',
    );
    const withoutTeam = within(workload).getByRole('row', { name: /^No team/ });
    expect(withoutTeam).toHaveTextContent('No teamIT Support4400');
    expect(linkIn(withoutTeam, '4 open in IT Support, no team')).toHaveAttribute(
      'href',
      `/tickets?${unfinished}&departmentId=dep-it&teamId=none`,
    );

    expect(linkIn(await panel('Agent performance'), '5 open tickets of Priya Nair')).toHaveAttribute(
      'href',
      `/tickets?${unfinished}&departmentId=dep-it&assignee=agent-2`,
    );
  });

  it('shows an agent their own work, and nothing about the performance of others', async () => {
    const api = stubTicketApi(dashboardRoutes, agent);
    renderApp('/');

    const mine = await panel('Assigned to me');
    expect(await within(mine).findByRole('link', { name: 'Laptop does not start' })).toHaveAttribute(
      'href',
      '/tickets/ticket-1',
    );
    expect(linkIn(mine, 'View all 11 tickets: Assigned to me')).toHaveAttribute(
      'href',
      `/tickets?view=mine&${unfinished}&sort=-priority`,
    );
    expect(api.to('GET /tickets').map(({ query }) => query.toString())).toContain(
      `page=1&pageSize=5&sort=-priority&${unfinished}&assignee=me`,
    );
    expect(
      await screen.findByText('set the status to Waiting for requester', { exact: false }),
    ).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Agent performance' })).not.toBeInTheDocument();
    expect(api.to('GET /dashboard/performance')).toHaveLength(0);
  });

  it('shows a requester their own tickets, and asks for nothing about teams', async () => {
    const api = stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/summary': () => Response.json({ ...summary, slaCompliance: null, slaBreached: null }),
      },
      testUser,
    );
    renderApp('/');

    const mine = await panel('My open tickets');
    expect(await within(mine).findByRole('link', { name: 'Laptop does not start' })).toBeInTheDocument();
    expect(await panel('Upcoming deadlines')).toBeInTheDocument();
    for (const name of ['Assigned to me', 'Urgent tickets', 'Team workload', 'Agent performance']) {
      expect(screen.queryByRole('region', { name })).not.toBeInTheDocument();
    }
    expect(await screen.findByRole('link', { name: /^Overdue/ })).toBeInTheDocument();
    expect(screen.queryByText(/SLA/)).not.toBeInTheDocument();
    expect(api.to('GET /tickets').filter(({ query }) => query.has('sla'))).toHaveLength(0);
    expect(api.to('GET /dashboard/workload')).toHaveLength(0);
    expect(api.to('GET /dashboard/performance')).toHaveLength(0);
  });

  it('says so when there is nothing yet', async () => {
    stubTicketApi(
      {
        ...dashboardRoutes,
        'GET /dashboard/summary': () =>
          Response.json({
            ...summary,
            resolved: { current: 0, previous: 0 },
            averageResolutionMinutes: { current: null, previous: null },
          }),
        'GET /dashboard/trends': () =>
          Response.json({
            ...trends,
            points: trends.points.map((point) => ({
              ...point,
              created: 0,
              resolved: 0,
              averageResolutionMinutes: null,
            })),
          }),
        'GET /dashboard/breakdowns': () => Response.json({ ...breakdowns, total: 0, departments: [] }),
        'GET /dashboard/workload': () => Response.json({ teams: [] }),
        'GET /dashboard/activity': () => Response.json([]),
        'GET /tickets': () => page([]),
      },
      agent,
    );
    renderApp('/');

    expect(await screen.findByText('No ticket was opened or resolved in this period.')).toBeInTheDocument();
    expect(screen.getByText('Nothing was resolved in this period.')).toBeInTheDocument();
    expect(await screen.findByText('Nothing is assigned to you.')).toBeInTheDocument();
    expect(await screen.findByText(/You do not belong to a team yet/)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /^Average time to resolve/ })).not.toBeInTheDocument();
  });
});
