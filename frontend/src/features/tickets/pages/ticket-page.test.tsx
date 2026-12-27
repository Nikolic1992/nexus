import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { problem, renderApp, testUser } from '@/test/render-app';
import { target } from '@/test/sla-data';
import { agent, asRequester, comment, historyEntry, page, stubTicketApi, ticket } from '@/test/ticket-data';
import type { TicketDetail } from '../schemas/ticket.schemas';

const read = 'GET /tickets/ticket-1';
const answer = (changes: Partial<TicketDetail> = {}) => Response.json({ ...ticket, ...changes });
const conflict = () => problem(409, 'concurrency.conflict', 'This ticket has changed');
const noContent = () => new Response(null, { status: 204 });
const press = async (name: string | RegExp) => {
  await userEvent.click(await screen.findByRole('button', { name }));
};

describe('Ticket workspace', () => {
  it('shows the ticket, its number in the trail, and loads everything once', async () => {
    const api = stubTicketApi({ [read]: () => answer() });
    renderApp('/tickets/ticket-1');

    expect(await screen.findByRole('heading', { name: 'Laptop does not start' })).toBeInTheDocument();
    expect(
      within(screen.getByRole('navigation', { name: 'Breadcrumb' })).getByText('NEX-000128'),
    ).toBeVisible();
    expect(screen.getByRole('article', { name: 'Hannah Fischer asked' })).toHaveTextContent('Black screen');
    await screen.findByRole('button', { name: 'Send reply' });
    expect(api.to(read)).toHaveLength(1);
    expect(api.to('GET /tickets/ticket-1/comments')).toHaveLength(1);
  });

  it('says that it is loading', async () => {
    stubTicketApi({ [read]: () => new Promise<Response>(() => undefined) });
    renderApp('/tickets/ticket-1');

    expect(await screen.findByText('Loading ticket')).toBeInTheDocument();
  });

  it('does not say whether a ticket exists that the user may not see', async () => {
    stubTicketApi({ [read]: () => problem(404, 'resource.not_found', 'Not found') });
    renderApp('/tickets/ticket-1');

    expect(await screen.findByRole('heading', { name: 'Ticket not found' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Go to your tickets' })).toHaveAttribute('href', '/tickets');
  });

  it('explains another failure and recovers', async () => {
    let broken = true;
    stubTicketApi({ [read]: () => (broken ? problem(400, 'odd', 'Something odd happened') : answer()) });
    renderApp('/tickets/ticket-1');

    expect(await screen.findByRole('alert')).toHaveTextContent('Something odd happened');
    broken = false;
    await press('Try again');

    expect(await screen.findByRole('heading', { name: 'Laptop does not start' })).toBeInTheDocument();
  });

  it('shows the activity on request, and keeps a half-written reply', async () => {
    stubTicketApi({ [read]: () => answer(), 'GET /tickets/ticket-1/history': () => page([historyEntry()]) });
    const { router } = renderApp('/tickets/ticket-1');
    await userEvent.type(await screen.findByLabelText('Reply'), 'Half a sen');

    await userEvent.click(screen.getByRole('tab', { name: 'Activity' }));
    expect(await screen.findByText('changed the status', { exact: false })).toBeInTheDocument();
    expect(screen.getByText('Waiting for requester')).toBeInTheDocument();
    expect(router.state.location.search).toBe('?tab=activity');

    await userEvent.click(screen.getByRole('tab', { name: 'Conversation' }));
    expect(screen.getByLabelText('Reply')).toHaveValue('Half a sen');
  });
});

describe('Service level of a ticket', () => {
  it('shows each target, and the most urgent one at the top', async () => {
    stubTicketApi({
      [read]: () =>
        answer({
          sla: [
            target(-60, { kind: 'FirstResponse', state: null, completedAt: '2027-01-04T08:30:00Z' }),
            target(80, { state: 'AtRisk' }),
          ],
        }),
    });
    renderApp('/tickets/ticket-1');

    const section = within(await screen.findByRole('region', { name: 'Service level' }));
    const [response, resolution] = section.getAllByRole('listitem');
    expect(response).toHaveTextContent('First responseMissedTarget 4 h');
    expect(resolution).toHaveTextContent('ResolutionAt risk:1 h 20 min leftTarget 4 h');
    expect(screen.getByText('At risk, resolution:').parentElement).toHaveTextContent('1 h 20 min left');
  });

  it('says that nothing is measured, and tells a requester nothing at all', async () => {
    let targets: TicketDetail['sla'] = [];
    stubTicketApi({ [read]: () => answer({ sla: targets }) });
    const first = renderApp('/tickets/ticket-1');
    expect(await screen.findByText('No target applies to this ticket.')).toBeInTheDocument();

    targets = null;
    await first.queryClient.invalidateQueries();
    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'Service level' })).not.toBeInTheDocument();
    });
  });

  it('turns to breached while somebody is looking at it', async () => {
    const timers = vi.spyOn(window, 'setInterval');
    stubTicketApi({ [read]: () => answer({ sla: [target(20)] }) });
    renderApp('/tickets/ticket-1');
    const section = await screen.findByRole('region', { name: 'Service level' });
    expect(section).toHaveTextContent('On track:20 min left');

    vi.spyOn(Date, 'now').mockReturnValue(Date.now() + 21 * 60_000);
    act(() => {
      for (const [tick, delay] of timers.mock.calls) if (delay === 15_000) (tick as () => void)();
    });

    expect(section).toHaveTextContent('Breached:< 1 min late');
    expect(screen.getByText('Breached, resolution:')).toBeInTheDocument();
  });

  it('names NEXUS where no person acted, with the reason', async () => {
    stubTicketApi({
      [read]: () => answer(),
      'GET /tickets/ticket-1/history': () =>
        page([
          historyEntry({
            id: 'a',
            actor: null,
            action: 'Escalated',
            isInternal: true,
            changes: [
              { field: 'target', from: null, to: 'Resolution' },
              { field: 'trigger', from: null, to: 'Breached' },
            ],
          }),
          historyEntry({ id: 'b', actor: null, action: 'SomethingNewer', changes: [] }),
        ]),
    });
    renderApp('/tickets/ticket-1?tab=activity');

    const entry = (await screen.findByText('escalated the ticket', { exact: false })).closest('li');
    expect(entry).toHaveTextContent('NEXUS');
    expect(entry).toHaveTextContent('The deadline was missed');
    expect(screen.getAllByText('NEXUS', { selector: 'li span' })).toHaveLength(2);
  });
});

describe('Internal notes and public replies', () => {
  const comments = 'POST /tickets/ticket-1/comments';

  it('are told apart by name, not only by colour', async () => {
    stubTicketApi({
      [read]: () => answer(),
      'GET /tickets/ticket-1/comments': () =>
        page([
          comment({ id: 'b', isInternal: true, body: 'Third failure this year.' }),
          comment({ id: 'a' }),
        ]),
    });
    renderApp('/tickets/ticket-1');

    const note = await screen.findByRole('article', { name: 'Tomas Novak wrote an internal note' });
    expect(note).toHaveTextContent('Third failure this year.');
    expect(within(note).getByText('Internal note')).toBeInTheDocument();
    const reply = screen.getByRole('article', { name: 'Tomas Novak replied' });
    expect(within(reply).queryByText('Internal note')).not.toBeInTheDocument();
  });

  it('start as a public reply, and a note needs a choice and a differently named button', async () => {
    const api = stubTicketApi({
      [read]: () => answer(),
      [comments]: () => Response.json(comment({ isInternal: true }), { status: 201 }),
    });
    renderApp('/tickets/ticket-1');
    expect(await screen.findByRole('radio', { name: 'Public reply' })).toBeChecked();
    expect(screen.getByLabelText('Reply')).toHaveAccessibleDescription('Hannah Fischer will see this.');

    await userEvent.click(screen.getByRole('radio', { name: 'Internal note' }));
    expect(screen.queryByRole('button', { name: 'Send reply' })).not.toBeInTheDocument();
    await userEvent.type(screen.getByRole('textbox', { name: 'Internal note' }), 'Order a new board.');
    await press('Add internal note');

    // The next message is public again, and starts empty.
    expect(await screen.findByLabelText('Reply')).toHaveValue('');
    expect(api.to(comments).map(({ body }) => body)).toEqual([
      { body: 'Order a new board.', isInternal: true },
    ]);
    expect(api.to(comments)[0]?.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('notify the colleagues whose names are picked after an @', async () => {
    const people = [
      { id: 'agent-2', displayName: 'Priya Nair' },
      { id: 'agent-3', displayName: 'Priyanka Rao' },
    ];
    const api = stubTicketApi({
      [read]: () => answer(),
      [comments]: () => Response.json(comment({ isInternal: true }), { status: 201 }),
      'GET /tickets/ticket-1/colleagues': () => Response.json(people),
    });
    renderApp('/tickets/ticket-1');
    await userEvent.click(await screen.findByRole('radio', { name: 'Internal note' }));
    const note = screen.getByRole('textbox', { name: 'Internal note' });

    await userEvent.type(note, 'Ask @Pri');
    expect(await screen.findByRole('option', { name: /Priya Nair/, selected: true })).toBeInTheDocument();
    await waitFor(() => {
      expect(api.to('GET /tickets/ticket-1/colleagues').at(-1)?.query.get('search')).toBe('Pri');
    });
    await userEvent.keyboard('{Enter}');
    expect(note).toHaveValue('Ask @Priya Nair ');
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument();

    await userEvent.type(note, 'or @Pri');
    await userEvent.click(await screen.findByRole('option', { name: /Priyanka Rao/ }));
    // Somebody whose name is deleted again is not told.
    await userEvent.type(note, '{Backspace}{Backspace}');
    await press('Add internal note');

    await waitFor(() => {
      expect(api.to(comments).map(({ body }) => body)).toEqual([
        { body: 'Ask @Priya Nair or @Priyanka Ra', isInternal: true, mentions: ['agent-2'] },
      ]);
    });
  });

  it('are never offered to a requester', async () => {
    const api = stubTicketApi(
      { [read]: () => answer(asRequester), [comments]: () => Response.json(comment(), { status: 201 }) },
      testUser,
    );
    renderApp('/tickets/ticket-1');
    await userEvent.type(await screen.findByLabelText('Reply'), 'It works now.');
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
    expect(screen.queryByText(/internal/i)).not.toBeInTheDocument();

    await press('Send reply');

    await waitFor(() => {
      expect(screen.getByLabelText('Reply')).toHaveValue('');
    });
    expect(api.to(comments)[0]?.body).toEqual({ body: 'It works now.', isInternal: false });
  });

  it('keep the text when sending fails', async () => {
    stubTicketApi({
      [read]: () => answer(),
      [comments]: () => problem(422, 'ticket.closed', 'This ticket is closed'),
    });
    renderApp('/tickets/ticket-1');
    await userEvent.type(await screen.findByLabelText('Reply'), 'Hello');

    await press('Send reply');

    expect(await screen.findByRole('alert')).toHaveTextContent('This ticket is closed');
    expect(screen.getByLabelText('Reply')).toHaveValue('Hello');
  });

  it('keep the message when only its file is refused', async () => {
    stubTicketApi({
      [read]: () => answer(),
      [comments]: () => Response.json(comment(), { status: 201 }),
      'POST /tickets/ticket-1/attachments': () =>
        problem(400, 'validation', 'Invalid', { file: ['The content does not match a PNG file.'] }),
    });
    renderApp('/tickets/ticket-1');
    await userEvent.type(await screen.findByLabelText('Reply'), 'See the picture.');
    await userEvent.upload(screen.getByLabelText('Files to attach'), new File(['x'], 'photo.png'));

    await press('Send reply');

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'photo.png: The content does not match a PNG file.',
    );
    expect(screen.getByLabelText('Reply')).toHaveValue('');
  });
});

describe('Controls', () => {
  it('follow what the server allows an agent', async () => {
    const api = stubTicketApi({
      [read]: () => answer(),
      'POST /tickets/ticket-1/status': () =>
        answer({ status: 'InProgress', version: 5, allowedStatuses: [] }),
    });
    renderApp('/tickets/ticket-1');
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Assign' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'More actions' })).not.toBeInTheDocument();

    await press('Change status');
    expect((await screen.findAllByRole('menuitem')).map((item) => item.textContent)).toEqual([
      'Start work',
      'Resolve',
    ]);
    await userEvent.click(screen.getByRole('menuitem', { name: 'Start work' }));

    expect(await screen.findByText('In progress')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Change status' })).not.toBeInTheDocument();
    expect(api.to('POST /tickets/ticket-1/status')[0]?.body).toEqual({ version: 4, status: 'InProgress' });
  });

  it('leave a requester with replying and watching', async () => {
    const api = stubTicketApi({ [read]: () => answer(asRequester) }, testUser);
    renderApp('/tickets/ticket-1');
    await screen.findByRole('button', { name: 'Send reply' });

    for (const name of ['Edit', 'Assign', 'Change status', 'More actions', 'Assign to me', 'Link ticket']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
    }
    expect(screen.getByRole('button', { name: 'Watch' })).toBeInTheDocument();
    expect(api.calls.map(({ path }) => path)).not.toContain('/assignees');
  });

  it('replace the composer on a closed ticket', async () => {
    stubTicketApi({
      [read]: () =>
        answer({
          status: 'Closed',
          allowedStatuses: ['Reopened'],
          abilities: { edit: false, assign: false, reply: false, writeNotes: false, delete: false },
        }),
    });
    renderApp('/tickets/ticket-1');

    expect(await screen.findByText(/Reopen it to continue the conversation/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Send reply' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reopen' })).toBeInTheDocument();
  });

  it('take a ticket with one press', async () => {
    const api = stubTicketApi({
      [read]: () => answer(),
      'POST /tickets/ticket-1/assign': () =>
        answer({ version: 5, assignee: { id: agent.id, displayName: agent.displayName } }),
    });
    renderApp('/tickets/ticket-1');

    await press('Assign to me');

    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'Assign to me' })).not.toBeInTheDocument();
    });
    expect(api.to('POST /tickets/ticket-1/assign')[0]?.body).toEqual({
      version: 4,
      departmentId: 'dep-it',
      teamId: null,
      assigneeId: agent.id,
    });
  });

  it('leave the focus in a field that was submitted with Enter', async () => {
    const api = stubTicketApi({ [read]: () => answer(), 'POST /tickets/ticket-1/related': () => answer() });
    renderApp('/tickets/ticket-1');
    const field = await screen.findByLabelText('Link a ticket by number');

    await userEvent.type(field, '7{Enter}');

    await waitFor(() => {
      expect(api.to('POST /tickets/ticket-1/related')).toHaveLength(1);
      expect(field).toHaveValue('');
    });
    expect(field).toHaveFocus();
  });

  it('take back a watch that failed', async () => {
    stubTicketApi({
      [read]: () => answer(),
      'PUT /tickets/ticket-1/watch': () => problem(400, 'odd', 'Something odd happened'),
    });
    renderApp('/tickets/ticket-1');

    await press('Watch');

    expect(await screen.findByRole('alert')).toHaveTextContent('Something odd happened');
    expect(screen.getByRole('button', { name: 'Watch' })).toHaveAttribute('aria-pressed', 'false');
  });

  it('delete only after a confirmation', async () => {
    const api = stubTicketApi({
      [read]: () => answer({ abilities: { ...ticket.abilities, delete: true } }),
      'DELETE /tickets/ticket-1': noContent,
      'GET /tickets': () => page([]),
    });
    const { router } = renderApp('/tickets/ticket-1');
    await press('More actions');
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Delete ticket' }));
    expect(api.to('DELETE /tickets/ticket-1')).toHaveLength(0);

    await press('Delete ticket');

    expect(await screen.findByText('NEX-000128 was deleted.')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/tickets');
    expect(api.to('DELETE /tickets/ticket-1')[0]?.query.get('version')).toBe('4');
  });

  it('transfer a ticket out of sight and say where it went', async () => {
    const api = stubTicketApi({
      [read]: () => answer({ category: { id: 'cat-hw', name: 'Hardware' } }),
      'POST /tickets/ticket-1/assign': noContent,
      'GET /tickets': () => page([]),
    });
    renderApp('/tickets/ticket-1');
    await press('Assign');
    const dialog = within(await screen.findByRole('dialog', { name: 'Assign NEX-000128' }));
    await userEvent.selectOptions(dialog.getByLabelText('Department'), 'Finance');
    expect(
      dialog.getByText(/The category is cleared. You will no longer be able to work on it./),
    ).toBeVisible();
    await userEvent.selectOptions(dialog.getByLabelText('Team'), 'Payables');

    await userEvent.click(dialog.getByRole('button', { name: 'Transfer' }));

    expect(await screen.findByText('NEX-000128 now belongs to Finance.')).toBeInTheDocument();
    expect(api.to('POST /tickets/ticket-1/assign')[0]?.body).toEqual({
      version: 4,
      departmentId: 'dep-fin',
      teamId: 'team-pay',
      assigneeId: null,
    });
  });
});

describe('Two people changing one ticket', () => {
  it('keeps what was typed, shows both values and saves on the latest version', async () => {
    let current: Partial<TicketDetail> = {};
    const patch = 'PATCH /tickets/ticket-1';
    const api = stubTicketApi({
      [read]: () => answer(current),
      [patch]: ({ body }) => {
        const { version, ...changes } = body as { version: number };
        if (version !== (current.version ?? ticket.version)) return conflict();
        current = { ...current, ...changes, version: version + 1 };
        return answer(current);
      },
    });
    renderApp('/tickets/ticket-1');
    await press('Edit');
    const dialog = within(await screen.findByRole('dialog', { name: 'Edit NEX-000128' }));
    const subject = dialog.getByLabelText('Subject');
    await userEvent.clear(subject);
    await userEvent.type(subject, 'My subject');
    await userEvent.selectOptions(dialog.getByLabelText('Priority'), 'Critical');

    current = { version: 5, subject: 'Their subject', priority: 'Low', tags: ['laptop', 'vpn'] };
    await userEvent.click(dialog.getByRole('button', { name: 'Save changes' }));

    const notice = await dialog.findByRole('alert');
    expect(notice).toHaveTextContent('Nothing has been saved yet');
    expect(notice).toHaveTextContent('Their subject');
    expect(subject).toHaveValue('My subject');
    expect(dialog.getByRole('button', { name: 'Remove tag vpn' })).toBeInTheDocument();

    await userEvent.click(dialog.getByRole('button', { name: 'Use their priority' }));
    expect(dialog.getByLabelText('Priority')).toHaveValue('Low');
    expect(subject).toHaveValue('My subject');
    await userEvent.click(dialog.getByRole('button', { name: 'Save over the latest version' }));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(screen.getByRole('heading', { name: 'My subject' })).toBeInTheDocument();
    expect(api.to(patch).map(({ body }) => body)).toEqual([
      { version: 4, subject: 'My subject', priority: 'Critical' },
      { version: 5, subject: 'My subject' },
    ]);
  });

  it('reloads the ticket when a status change came too late', async () => {
    let late = false;
    stubTicketApi({
      [read]: () =>
        late ? answer({ status: 'Resolved', version: 5, allowedStatuses: ['Closed'] }) : answer(),
      'POST /tickets/ticket-1/status': () => {
        late = true;
        return conflict();
      },
    });
    renderApp('/tickets/ticket-1');
    await press('Change status');
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Start work' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Someone else changed this ticket first');
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument();
  });

  it('assigns on the latest version after a conflict was shown', async () => {
    let current: Partial<TicketDetail> = {};
    const api = stubTicketApi({
      [read]: () => answer(current),
      'POST /tickets/ticket-1/assign': ({ body }) => {
        if ((body as { version: number }).version === 5) return answer({ ...current, version: 6 });
        current = { version: 5, assignee: { id: 'agent-2', displayName: 'Priya Nair' } };
        return conflict();
      },
    });
    renderApp('/tickets/ticket-1');
    await press('Assign');
    const dialog = within(await screen.findByRole('dialog'));
    await dialog.findByRole('option', { name: 'Tomas Novak' });
    await userEvent.selectOptions(dialog.getByLabelText('Assignee'), 'Tomas Novak');
    await userEvent.click(dialog.getByRole('button', { name: 'Assign' }));

    expect(await dialog.findByRole('alert')).toHaveTextContent('Someone else changed this ticket first');
    expect(dialog.getByText(/Now with IT Support, Priya Nair/)).toBeInTheDocument();
    await userEvent.click(dialog.getByRole('button', { name: 'Assign' }));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(
      api.to('POST /tickets/ticket-1/assign').map(({ body }) => (body as { version: number }).version),
    ).toEqual([4, 5]);
  });
});
