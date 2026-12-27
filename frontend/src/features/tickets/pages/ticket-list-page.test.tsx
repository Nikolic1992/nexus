import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { problem, renderApp, testUser } from '@/test/render-app';
import { clock } from '@/test/sla-data';
import { listItem, page, stubTicketApi } from '@/test/ticket-data';

const list = 'GET /tickets';

describe('Ticket list', () => {
  it('makes one request for route loader and page together', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()]) });
    renderApp('/tickets');

    const row = await screen.findByRole('row', { name: /Laptop does not start/ });

    expect(within(row).getByRole('link')).toHaveAttribute('href', '/tickets/ticket-1');
    expect(row).toHaveTextContent('NEX-000128');
    expect(api.to(list)).toHaveLength(1);
  });

  it('asks the API for exactly what the address describes', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()], 60) });
    renderApp('/tickets?view=mine&status=Open&status=New&search=vpn&sort=-priority&page=2');
    await screen.findByRole('row', { name: /Laptop/ });

    const query = api.to(list)[0]?.query;
    expect(query?.toString()).toBe(
      'page=2&pageSize=25&sort=-priority&search=vpn&status=Open&status=New&assignee=me',
    );
    expect(screen.getByRole('button', { name: 'Assigned to me' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'Status, 2 selected' })).toBeInTheDocument();
    expect(screen.getByRole('searchbox', { name: 'Search tickets' })).toHaveValue('vpn');
    expect(screen.getByRole('columnheader', { name: 'Priority' })).toHaveAttribute('aria-sort', 'descending');
  });

  it('keeps filters in the address, starts again at page one, and undoes them with Back', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()], 60) });
    const { router } = renderApp('/tickets?page=2');
    await screen.findByRole('row', { name: /Laptop/ });

    await userEvent.click(
      within(screen.getByRole('group', { name: 'Filters' })).getByRole('button', { name: 'Priority' }),
    );
    await userEvent.click(await screen.findByRole('menuitemcheckbox', { name: 'Critical' }));
    await waitFor(() => {
      expect(router.state.location.search).toBe('?priority=Critical');
    });
    await waitFor(() => {
      expect(api.to(list).at(-1)?.query.toString()).toBe(
        'page=1&pageSize=25&sort=-updatedAt&priority=Critical',
      );
    });

    await router.navigate(-1);
    await waitFor(() => {
      expect(router.state.location.search).toBe('?page=2');
    });
  });

  it('says which days a link from the dashboard chose, and lets go of them', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()]) });
    const { router } = renderApp('/tickets?status=Open&resolvedFrom=2026-12-28&resolvedTo=2027-01-03');
    await screen.findByRole('row', { name: /Laptop/ });

    expect(api.to(list)[0]?.query.get('resolvedFrom')).toBe('2026-12-28');
    await userEvent.click(
      screen.getByRole('button', { name: 'Remove filter: Resolved 28 Dec 2026 – 3 Jan 2027' }),
    );
    await waitFor(() => {
      expect(router.state.location.search).toBe('?status=Open');
    });
  });

  it('shows overdue or due soon, never both', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()]) });
    const { router } = renderApp('/tickets?overdue=true');

    await userEvent.click(await screen.findByRole('button', { name: 'Due soon' }));
    await waitFor(() => {
      expect(router.state.location.search).toBe('?dueSoon=true');
    });
    await waitFor(() => {
      expect(api.to(list).at(-1)?.query.get('dueSoon')).toBe('true');
    });
  });

  it('searches once typing pauses', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()]) });
    const { router } = renderApp('/tickets');
    await screen.findByRole('row', { name: /Laptop/ });

    await userEvent.type(screen.getByRole('searchbox', { name: 'Search tickets' }), 'printer');

    await waitFor(() => {
      expect(router.state.location.search).toBe('?search=printer');
    });
    expect(api.to(list).map(({ query }) => query.get('search'))).toEqual([null, 'printer']);
  });

  it('sorts on the server when a heading is pressed', async () => {
    stubTicketApi({ [list]: () => page([listItem()]) });
    const { router } = renderApp('/tickets');

    await userEvent.click(await screen.findByRole('button', { name: 'Due' }));
    await waitFor(() => {
      expect(router.state.location.search).toBe('?sort=dueAt');
    });
    await userEvent.click(screen.getByRole('button', { name: 'Due' }));
    await waitFor(() => {
      expect(router.state.location.search).toBe('?sort=-dueAt');
    });
  });

  it('says how much time each ticket has left, and leaves out tickets without a target', async () => {
    stubTicketApi({
      [list]: () =>
        page([
          listItem({ id: 'a', subject: 'Late', sla: clock(-180) }),
          listItem({ id: 'b', subject: 'Close', sla: clock(25, { state: 'AtRisk', kind: 'FirstResponse' }) }),
          listItem({ id: 'c', subject: 'Waiting', sla: clock(1, { state: 'Paused', dueAt: null }) }),
          listItem({ id: 'd', subject: 'Unmeasured' }),
        ]),
    });
    renderApp('/tickets');

    expect(await screen.findByRole('row', { name: /^Select.*Late/ })).toHaveTextContent(
      /Breached:.*late.*Resolution/,
    );
    expect(screen.getByRole('row', { name: /Close/ })).toHaveTextContent('At risk:25 min leftFirst response');
    expect(screen.getByRole('row', { name: /Waiting/ })).toHaveTextContent('Paused:PausedResolution');
    expect(screen.getByRole('row', { name: /Unmeasured/ })).not.toHaveTextContent('Resolution');
  });

  it('filters and sorts by the SLA', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()]) });
    const { router } = renderApp('/tickets');
    await screen.findByRole('row', { name: /Laptop/ });

    await userEvent.click(
      within(screen.getByRole('group', { name: 'Filters' })).getByRole('button', { name: 'SLA' }),
    );
    await userEvent.click(await screen.findByRole('menuitemcheckbox', { name: 'Breached' }));
    await waitFor(() => {
      expect(router.state.location.search).toBe('?sla=Breached');
    });
    await userEvent.keyboard('{Escape}');
    await userEvent.click(
      within(await screen.findByRole('columnheader', { name: 'SLA' })).getByRole('button', { name: 'SLA' }),
    );

    await waitFor(() => {
      expect(api.to(list).at(-1)?.query.toString()).toBe('page=1&pageSize=25&sort=slaDueAt&sla=Breached');
    });
  });

  it('turns pages', async () => {
    stubTicketApi({ [list]: () => page([listItem()], 60) });
    const { router } = renderApp('/tickets?status=Open');
    await screen.findByText('1–25 of 60');
    expect(screen.getByRole('button', { name: 'Previous page' })).toBeDisabled();

    await userEvent.click(screen.getByRole('button', { name: 'Next page' }));

    await waitFor(() => {
      expect(router.state.location.search).toBe('?status=Open&page=2');
    });
  });

  it('says that it is loading', async () => {
    stubTicketApi({ [list]: () => new Promise<Response>(() => undefined) });
    renderApp('/tickets');

    expect(await screen.findByText('Loading tickets')).toBeInTheDocument();
  });

  it('explains a failure and recovers', async () => {
    let broken = true;
    stubTicketApi({
      [list]: () => (broken ? problem(403, 'auth.forbidden', 'You cannot do this') : page([listItem()])),
    });
    renderApp('/tickets');

    expect(await screen.findByRole('alert')).toHaveTextContent('You cannot do this');
    broken = false;
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('row', { name: /Laptop/ })).toBeInTheDocument();
  });

  it('tells an empty list from a filter that matches nothing', async () => {
    stubTicketApi({ [list]: () => page([]) }, testUser);
    renderApp('/tickets?priority=Low');

    expect(await screen.findByRole('heading', { name: 'No ticket matches' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Clear filters' }));

    expect(await screen.findByRole('heading', { name: 'You have no tickets yet' })).toBeInTheDocument();
  });

  it('offers a requester only what concerns their own tickets', async () => {
    const api = stubTicketApi({ [list]: () => page([listItem()]) }, testUser);
    renderApp('/tickets');
    await screen.findByRole('row', { name: /Laptop/ });

    expect(screen.getByRole('button', { name: 'My tickets' })).toBeInTheDocument();
    const filters = within(screen.getByRole('group', { name: 'Filters' }));
    expect(filters.getAllByRole('button').map((button) => button.textContent)).toEqual([
      'Status',
      'Priority',
      'Department',
      'Overdue',
      'Due soon',
    ]);
    expect(screen.queryByRole('button', { name: 'Unassigned' })).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Requester' })).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'SLA' })).not.toBeInTheDocument();
    expect(api.calls.map(({ path }) => path)).not.toContain('/assignees');
  });

  it('hides creation from people who may not create', async () => {
    stubTicketApi({ [list]: () => page([listItem()]) }, { ...testUser, permissions: ['tickets.read'] });
    renderApp('/tickets');
    await screen.findByRole('row', { name: /Laptop/ });

    expect(screen.queryByRole('link', { name: 'New ticket' })).not.toBeInTheDocument();
  });
});
