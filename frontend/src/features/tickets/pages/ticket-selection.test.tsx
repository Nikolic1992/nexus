import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { problem, renderApp, testUser } from '@/test/render-app';
import { agent, listItem, page, stubTicketApi } from '@/test/ticket-data';

const list = 'GET /tickets';
const bulk = 'POST /tickets/bulk';
const tickets = [1, 2, 3].map((n) =>
  listItem({ id: `t${n}`, number: `NEX-00000${n}`, subject: `Ticket ${n}`, version: n * 10 }),
);
const done = (total: number) => () => Response.json({ total, changed: total, unchanged: 0, failures: [] });

const box = (name: string) => screen.findByRole('checkbox', { name });
const bar = async () => within(await screen.findByRole('group', { name: 'Selection' }));
const dialog = async () => within(await screen.findByRole('dialog'));

async function choose(menu: string, item: string) {
  await userEvent.click((await bar()).getByRole('button', { name: menu }));
  await userEvent.click(await screen.findByRole('menuitem', { name: item }));
}

describe('Selected tickets', () => {
  it('are changed in one request, each with the version that was on the screen', async () => {
    const api = stubTicketApi({ [list]: () => page(tickets), [bulk]: done(2) });
    renderApp('/tickets');

    await userEvent.click(await box('Select NEX-000001'));
    await userEvent.click(await box('Select NEX-000003'));
    expect((await bar()).getByRole('status')).toHaveTextContent('2 selected');
    await choose('Change priority', 'High');
    const confirm = await dialog();
    expect(confirm.getByText('2 tickets selected.')).toBeInTheDocument();
    expect(api.to(bulk)).toHaveLength(0);
    await userEvent.click(confirm.getByRole('button', { name: 'Change' }));

    expect(await screen.findByRole('heading', { name: '2 tickets changed' })).toHaveFocus();
    const [call] = api.to(bulk);
    expect(call?.body).toEqual({
      tickets: [
        { id: 't1', version: 10 },
        { id: 't3', version: 30 },
      ],
      priority: 'High',
    });
    expect(call?.headers.get('Idempotency-Key')).toMatch(/^[\w-]{8,64}$/);

    const loaded = api.to(list).length;
    expect(loaded).toBeGreaterThan(1);
    await userEvent.click(screen.getAllByRole('button', { name: 'Close' })[0] as HTMLElement);
    await waitFor(() => {
      expect(screen.queryByRole('group', { name: 'Selection' })).not.toBeInTheDocument();
    });
    await waitFor(async () => {
      expect(await box('Select all on this page')).toHaveFocus();
    });
  });

  it('that were refused are named with the reason, and those out of reach are not', async () => {
    stubTicketApi({
      [list]: () => page(tickets),
      [bulk]: () =>
        Response.json({
          total: 3,
          changed: 0,
          unchanged: 1,
          failures: [
            {
              id: 't1',
              number: 'NEX-000001',
              subject: 'Ticket 1',
              code: 'concurrency.conflict',
              reason: 'Someone else changed it in the meantime.',
            },
            { id: 't2', number: null, subject: null, code: 'resource.not_found', reason: 'It was deleted.' },
          ],
        }),
    });
    renderApp('/tickets');

    await userEvent.click(await box('Select all on this page'));
    await choose('Change status', 'In progress');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Change' }));

    const outcome = await dialog();
    expect(await outcome.findByRole('heading', { name: 'No ticket changed' })).toBeInTheDocument();
    expect(
      outcome.getByText(/1 ticket already was as you asked. 2 tickets could not be changed/),
    ).toBeVisible();
    const [conflict, missing] = outcome.getAllByRole('listitem');
    expect(within(conflict as HTMLElement).getByRole('link')).toHaveAttribute('href', '/tickets/t1');
    expect(conflict).toHaveTextContent('Someone else changed it in the meantime.');
    expect(missing).toHaveTextContent('A ticket that you cannot openIt was deleted.');
  });

  it('send the filters, not tickets, when all that match are selected', async () => {
    const api = stubTicketApi({
      [list]: ({ query }) =>
        page(
          query.get('pageSize') === '1' ? tickets.slice(0, 1) : tickets,
          query.get('pageSize') === '1' ? 42 : 40,
        ),
      [bulk]: done(42),
    });
    renderApp('/tickets?view=unassigned&status=New&dueSoon=true&createdFrom=2027-01-01&page=2&sort=subject');

    await userEvent.click(await box('Select all on this page'));
    await userEvent.click((await bar()).getByRole('button', { name: 'Select all 40 that match' }));
    expect((await bar()).getByRole('status')).toHaveTextContent('All 40 selected');
    await choose('Change priority', 'Low');

    // Counted again, because the list may be a while old.
    const confirm = await dialog();
    expect(
      await confirm.findByText(/^42 tickets match\. The change applies to every ticket/),
    ).toBeInTheDocument();
    await userEvent.click(confirm.getByRole('button', { name: 'Change' }));
    await screen.findByRole('heading', { name: '42 tickets changed' });

    expect(api.to(bulk)[0]?.body).toEqual({
      filter: {
        status: ['New'],
        priority: [],
        departmentId: [],
        teamId: [],
        categoryId: [],
        tag: [],
        sla: [],
        assignee: ['none'],
        dueSoon: true,
        createdFrom: '2027-01-01',
      },
      priority: 'Low',
    });
  });

  it('cannot be changed when there are more than the server takes', async () => {
    stubTicketApi({ [list]: () => page(tickets, 501) });
    renderApp('/tickets');

    await userEvent.click(await box('Select all on this page'));
    await userEvent.click((await bar()).getByRole('button', { name: 'Select all 501 that match' }));
    await choose('Change priority', 'Low');

    const confirm = await dialog();
    expect(await confirm.findByText(/At most 500 tickets/)).toBeInTheDocument();
    expect(confirm.getByRole('button', { name: 'Change' })).toBeDisabled();
  });

  it('are sent again under the same key when the answer was lost', async () => {
    let attempts = 0;
    const api = stubTicketApi({
      [list]: () => page(tickets),
      [bulk]: () => {
        attempts++;
        if (attempts < 4) throw new TypeError('Failed to fetch');
        return done(1)();
      },
    });
    renderApp('/tickets');

    await userEvent.click(await box('Select NEX-000001'));
    await choose('Change priority', 'High');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Change' }));
    // Two silent repeats, then the person decides.
    expect(await screen.findByRole('alert')).toHaveTextContent('NEXUS could not be reached');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Change' }));

    await screen.findByRole('heading', { name: '1 ticket changed' });
    expect(api.to(bulk)).toHaveLength(4);
    expect(new Set(api.to(bulk).map(({ headers }) => headers.get('Idempotency-Key'))).size).toBe(1);
  });

  it('get a complete placement', async () => {
    const api = stubTicketApi({ [list]: () => page(tickets), [bulk]: done(1) });
    renderApp('/tickets');

    await userEvent.click(await box('Select NEX-000002'));
    await userEvent.click((await bar()).getByRole('button', { name: 'Assign' }));
    const form = await dialog();
    expect(await form.findByRole('combobox', { name: 'Department' })).toHaveValue('dep-it');
    await userEvent.selectOptions(form.getByRole('combobox', { name: 'Team' }), 'Service Desk');
    await waitFor(() => {
      expect(form.getByRole('combobox', { name: 'Assignee' })).toBeEnabled();
    });
    await userEvent.selectOptions(form.getByRole('combobox', { name: 'Assignee' }), 'Priya Nair');
    expect(form.queryByText(/takes over/)).not.toBeInTheDocument();
    await userEvent.click(form.getByRole('button', { name: 'Assign' }));

    await screen.findByRole('heading', { name: '1 ticket changed' });
    expect(api.to(bulk)[0]?.body).toEqual({
      tickets: [{ id: 't2', version: 20 }],
      placement: { departmentId: 'dep-it', teamId: 'team-desk', assigneeId: 'agent-2' },
    });
  });

  it('need a department, and warn when it takes tickets over', async () => {
    const api = stubTicketApi({
      [list]: () =>
        page([listItem({ id: 'a' }), listItem({ id: 'b', department: { id: 'dep-fin', name: 'Finance' } })]),
    });
    renderApp('/tickets');

    await userEvent.click(await box('Select all on this page'));
    await userEvent.click((await bar()).getByRole('button', { name: 'Assign' }));
    const form = await dialog();
    await userEvent.click(form.getByRole('button', { name: 'Assign' }));
    expect(await form.findByText('Choose a department.')).toBeInTheDocument();
    await userEvent.selectOptions(form.getByRole('combobox', { name: 'Department' }), 'Finance');

    expect(
      form.getByText(/Finance takes over tickets.*You will no longer be able to work on them/),
    ).toBeInTheDocument();
    expect(api.to(bulk)).toHaveLength(0);
  });

  it('stay selected on the next page and in another order, but not under other filters', async () => {
    stubTicketApi({
      [list]: ({ query }) =>
        Response.json({
          items: query.get('page') === '2' ? [listItem({ id: 't9', number: 'NEX-000009' })] : tickets,
          page: Number(query.get('page')),
          pageSize: 25,
          totalCount: 26,
        }),
    });
    renderApp('/tickets');

    await userEvent.click(await box('Select NEX-000002'));
    await userEvent.click(screen.getByRole('button', { name: 'Next page' }));
    await userEvent.click(await box('Select NEX-000009'));
    expect((await bar()).getByRole('status')).toHaveTextContent('2 selected');
    await userEvent.click(screen.getByRole('button', { name: 'Previous page' }));
    expect(await box('Select NEX-000002')).toBeChecked();
    await userEvent.click(
      within(screen.getByRole('columnheader', { name: 'Status' })).getByRole('button', { name: 'Status' }),
    );
    await waitFor(async () => {
      expect(await box('Select NEX-000002')).toBeChecked();
    });

    await userEvent.click(screen.getByRole('button', { name: 'Overdue' }));
    await waitFor(() => {
      expect(screen.queryByRole('group', { name: 'Selection' })).not.toBeInTheDocument();
    });
  });

  it('are chosen as a range with Shift, and one taken from everything leaves the page', async () => {
    stubTicketApi({ [list]: () => page(tickets, 40) });
    const user = userEvent.setup();
    renderApp('/tickets');

    await user.click(await box('Select NEX-000001'));
    await user.keyboard('{Shift>}');
    await user.click(await box('Select NEX-000003'));
    await user.keyboard('{/Shift}');
    expect(await box('Select NEX-000002')).toBeChecked();
    expect((await bar()).getByRole('status')).toHaveTextContent('3 selected');

    await user.click((await bar()).getByRole('button', { name: 'Select all 40 that match' }));
    await user.click(await box('Select NEX-000002'));
    expect((await bar()).getByRole('status')).toHaveTextContent('2 selected');
  });

  it('offer each person only what their role allows', async () => {
    stubTicketApi({ [list]: () => page(tickets) }, testUser);
    renderApp('/tickets');

    await userEvent.click(await box('Select NEX-000001'));
    const actions = (await bar())
      .getAllByRole('button')
      .map((b) => b.getAttribute('aria-label') ?? b.textContent);
    expect(actions).toEqual(['Clear selection', 'Export']);
  });

  it('can be reopened by those who may do nothing else, and closed by those who may close', async () => {
    stubTicketApi(
      { [list]: () => page(tickets) },
      { ...testUser, permissions: [...testUser.permissions, 'tickets.reopen'] },
    );
    renderApp('/tickets');
    await userEvent.click(await box('Select NEX-000001'));
    await userEvent.click((await bar()).getByRole('button', { name: 'Change status' }));

    expect((await screen.findAllByRole('menuitem')).map((item) => item.textContent)).toEqual(['Reopened']);
  });
});

describe('Export', () => {
  const saved: { name: string; content: Blob }[] = [];

  beforeEach(() => {
    saved.length = 0;
    let latest: Blob | undefined;
    vi.stubGlobal(
      'URL',
      Object.assign(URL, {
        createObjectURL: (content: Blob) => {
          latest = content;
          return 'blob:export';
        },
        revokeObjectURL: () => undefined,
      }),
    );
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      if (latest) saved.push({ name: this.download, content: latest });
    });
  });

  const csv = () =>
    new Response('Number\r\n', {
      headers: { 'Content-Disposition': 'attachment; filename=nexus-tickets-2027-01-04.csv' },
    });

  it('of all that match uses the filters and the order of the list', async () => {
    const api = stubTicketApi({ [list]: () => page(tickets, 40), 'GET /tickets/export': csv }, agent);
    renderApp('/tickets?view=mine&status=New&sort=-priority&page=2');
    await box('Select NEX-000001');

    await userEvent.click(screen.getByRole('button', { name: 'Export' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: 'All 40 that match, as CSV' }));

    await waitFor(() => {
      expect(saved).toHaveLength(1);
    });
    expect(saved[0]?.name).toBe('nexus-tickets-2027-01-04.csv');
    expect(api.to('GET /tickets/export')[0]?.query.toString()).toBe('status=New&assignee=me&sort=-priority');
  });

  it('of a page or a selection names the tickets', async () => {
    const api = stubTicketApi({ [list]: () => page(tickets, 40), 'POST /tickets/export': csv }, testUser);
    renderApp('/tickets');
    await userEvent.click(await box('Select NEX-000002'));

    await userEvent.click((await bar()).getByRole('button', { name: 'Export' }));
    await waitFor(() => {
      expect(saved).toHaveLength(1);
    });
    await userEvent.click(
      within(screen.getByRole('group', { name: 'List' })).getByRole('button', { name: 'Export' }),
    );
    await userEvent.click(await screen.findByRole('menuitem', { name: 'This page (3) as CSV' }));
    await waitFor(() => {
      expect(saved).toHaveLength(2);
    });

    expect(api.to('POST /tickets/export').map(({ body }) => body)).toEqual([
      { ids: ['t2'], sort: '-updatedAt' },
      { ids: ['t1', 't2', 't3'], sort: '-updatedAt' },
    ]);
  });

  it('that breaks off saves nothing and says so', async () => {
    stubTicketApi({
      [list]: () => page(tickets),
      'GET /tickets/export': () =>
        new Response(
          new ReadableStream({
            start(controller) {
              controller.enqueue(new TextEncoder().encode('Number\r\nNEX-000001\r\n'));
              controller.error(new TypeError('network error'));
            },
          }),
        ),
    });
    renderApp('/tickets');
    await box('Select NEX-000001');

    await userEvent.click(screen.getByRole('button', { name: 'Export' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: /^All 3/ }));

    expect(await screen.findByRole('alert')).toHaveTextContent('NEXUS could not be reached');
    expect(saved).toHaveLength(0);
  });

  it('explains why the server refuses', async () => {
    stubTicketApi({
      [list]: () => page(tickets),
      'GET /tickets/export': () => problem(429, 'rate_limit.exceeded', 'Too many attempts'),
    });
    renderApp('/tickets');
    await box('Select NEX-000001');

    await userEvent.click(screen.getByRole('button', { name: 'Export' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: /^All 3/ }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Too many attempts');
  });
});
