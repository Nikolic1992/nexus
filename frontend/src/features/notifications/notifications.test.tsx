import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { notification } from '@/test/administration-data';
import { problem, renderApp, testUser } from '@/test/render-app';
import { page, stubTicketApi, ticket } from '@/test/ticket-data';
import { textOf } from './notification-text';

const unread =
  (count: number, isMore = false) =>
  () =>
    Response.json({ count, isMore });
const noContent = () => new Response(null, { status: 204 });
const press = async (name: string | RegExp) => userEvent.click(await screen.findByRole('button', { name }));

describe('The bell', () => {
  it('says how much is unread, and loads the list only when it is opened', async () => {
    const api = stubTicketApi({
      'GET /tickets': () => page([]),
      'GET /notifications/unread-count': unread(99, true),
      'GET /notifications': () => page([notification()]),
    });
    renderApp('/tickets');
    const bell = await screen.findByRole('button', { name: 'Notifications, 99+ unread' });
    expect(api.to('GET /notifications')).toHaveLength(0);

    await userEvent.click(bell);

    const list = within(await screen.findByRole('list', { name: 'Notifications' }));
    expect(list.getByRole('link')).toHaveTextContent('Unread: Hannah Fischer repliedNEX-000128 Laptop');
    expect(api.to('GET /notifications')[0]?.query.toString()).toBe('page=1&pageSize=10&unread=false');
  });

  it('opens the ticket, and marks the notification as read', async () => {
    let count = 1;
    const api = stubTicketApi({
      'GET /tickets': () => page([]),
      'GET /tickets/ticket-1': () => Response.json(ticket),
      'GET /notifications/unread-count': () => Response.json({ count, isMore: false }),
      'GET /notifications': () => page([notification()]),
      'POST /notifications/news-1/read': () => {
        count = 0;
        return noContent();
      },
    });
    const { router } = renderApp('/tickets');

    await press('Notifications, 1 unread');
    await userEvent.click(await screen.findByRole('link', { name: /Hannah Fischer replied/ }));

    expect(await screen.findByRole('heading', { name: ticket.subject, level: 1 })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/tickets/ticket-1');
    expect(await screen.findByRole('button', { name: 'Notifications' })).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Notifications' })).not.toBeInTheDocument();
    expect(api.to('POST /notifications/news-1/read')).toHaveLength(1);
  });

  it('marks everything as read up to the newest that is shown, not what came since', async () => {
    const api = stubTicketApi({
      'GET /tickets': () => page([]),
      'GET /notifications/unread-count': unread(2),
      'GET /notifications': () => page([notification(), notification({ id: 'news-0', isRead: true })]),
      'POST /notifications/read-all': noContent,
    });
    renderApp('/tickets');

    await press('Notifications, 2 unread');
    await press('Mark all as read');

    await waitFor(() => {
      expect(api.to('POST /notifications/read-all').map(({ body }) => body)).toEqual([
        { through: '2027-01-04T09:30:00.123456Z' },
      ]);
    });
  });

  it('is left without a number when that cannot be loaded', async () => {
    stubTicketApi({
      'GET /tickets': () => page([]),
      'GET /notifications/unread-count': () => problem(400, 'odd', 'Something odd happened'),
      'GET /notifications': () => page([]),
    });
    renderApp('/tickets');

    await press('Notifications');

    expect(await screen.findByText(/^Nothing yet/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Mark all as read' })).not.toBeInTheDocument();
  });
});

describe('The history of notifications', () => {
  it('is open to a requester, turns pages on the server and can leave out what is read', async () => {
    const api = stubTicketApi(
      {
        'GET /notifications/unread-count': unread(1),
        'GET /notifications': ({ query }) =>
          Response.json({
            items: [notification()],
            page: Number(query.get('page')),
            pageSize: 25,
            totalCount: 60,
          }),
      },
      testUser,
    );
    const { router } = renderApp('/notifications');

    await screen.findByText('1–25 of 60');
    await press('Next page');
    await screen.findByText('26–50 of 60');
    expect(router.state.location.search).toBe('?page=2');
    // The newest is on another page, so nobody knows here up to when everything was seen.
    expect(screen.queryByRole('button', { name: 'Mark all as read' })).not.toBeInTheDocument();

    await press('Unread');

    await waitFor(() => {
      expect(api.to('GET /notifications').at(-1)?.query.toString()).toBe('page=1&pageSize=25&unread=true');
    });
    expect(router.state.location.search).toBe('?show=unread');
  });

  it('marks one as read without opening its ticket', async () => {
    const api = stubTicketApi({
      'GET /notifications': () => page([notification()]),
      'POST /notifications/news-1/read': noContent,
    });
    const { router } = renderApp('/notifications');

    await press('Mark as read: Hannah Fischer replied, NEX-000128');

    await waitFor(() => {
      expect(api.to('POST /notifications/news-1/read')).toHaveLength(1);
    });
    expect(router.state.location.pathname).toBe('/notifications');
  });
});

describe('Notification settings', () => {
  const kinds = (disabled: string[]) =>
    ['Assigned', 'Commented', 'Resolved'].map((kind) => ({ kind, isEnabled: !disabled.includes(kind) }));

  it('are saved as what somebody does not want to hear about', async () => {
    const api = stubTicketApi({
      'GET /notifications': () => page([]),
      'GET /notifications/preferences': () => Response.json(kinds(['Resolved'])),
      'PUT /notifications/preferences': () => Response.json(kinds(['Commented'])),
    });
    const { router } = renderApp('/notifications?settings=open');
    const dialog = within(await screen.findByRole('dialog', { name: 'Notification settings' }));

    expect(await dialog.findByRole('checkbox', { name: /^A ticket is assigned/ })).toBeChecked();
    expect(dialog.getByRole('checkbox', { name: /^A ticket is resolved/ })).not.toBeChecked();
    await userEvent.click(dialog.getByRole('checkbox', { name: /^A ticket is resolved/ }));
    await userEvent.click(dialog.getByRole('checkbox', { name: /^Somebody replies/ }));
    await userEvent.click(dialog.getByRole('button', { name: 'Save settings' }));

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
    expect(api.to('PUT /notifications/preferences').map(({ body }) => body)).toEqual([
      { disabled: ['Commented'] },
    ]);
    expect(router.state.location.search).toBe('');
  });

  it('keep the choice when saving fails', async () => {
    stubTicketApi({
      'GET /notifications': () => page([]),
      'GET /notifications/preferences': () => Response.json(kinds([])),
      'PUT /notifications/preferences': () => problem(400, 'odd', 'Something odd happened'),
    });
    renderApp('/notifications?settings=open');
    const dialog = within(await screen.findByRole('dialog'));

    await userEvent.click(await dialog.findByRole('checkbox', { name: /^Somebody replies/ }));
    await userEvent.click(dialog.getByRole('button', { name: 'Save settings' }));

    expect(await dialog.findByRole('alert')).toHaveTextContent('Something odd happened');
    expect(dialog.getByRole('checkbox', { name: /^Somebody replies/ })).not.toBeChecked();
  });
});

describe('The text of a notification', () => {
  const actor = { id: 'x', displayName: 'Ana Marković' };
  const change = (field: string, to: string) => [{ field, from: null, to }];

  it.each([
    [{ kind: 'Assigned', actor: null, changes: [] }, 'NEXUS assigned this ticket to you'],
    [
      { kind: 'PriorityChanged', actor, changes: change('priority', 'High') },
      'Ana Marković set the priority to High',
    ],
    [{ kind: 'Mentioned', actor, changes: [] }, 'Ana Marković mentioned you in an internal note'],
    [
      { kind: 'SlaBreached', actor: null, changes: change('target', 'FirstResponse') },
      'The deadline for the first response was missed',
    ],
    [{ kind: 'FromALaterRelease', actor, changes: [] }, 'Ana Marković changed this ticket'],
  ])('says who did what', (item, text) => {
    expect(textOf(item)).toBe(text);
  });
});
