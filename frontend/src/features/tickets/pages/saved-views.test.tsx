import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { problem, renderApp } from '@/test/render-app';
import { listItem, page, stubTicketApi } from '@/test/ticket-data';

const list = 'GET /tickets';
const tickets = { [list]: () => page([listItem()], 60) };
const urgent = {
  id: 'v1',
  name: 'Urgent',
  filter: { priority: ['Critical'], assignee: ['none'] },
  sort: 'dueAt',
};

const openMenu = async (name: string | RegExp = 'Saved views') =>
  userEvent.click(await screen.findByRole('button', { name }));

describe('Saved views', () => {
  it('keep the filters and the order under a name', async () => {
    const api = stubTicketApi({
      ...tickets,
      'POST /saved-views': ({ body }) => Response.json({ id: 'v9', ...(body as object) }, { status: 201 }),
    });
    const { router } = renderApp('/tickets?view=mine&status=Open&dueSoon=true&sort=-priority&page=2');

    await openMenu();
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Save this view…' }));
    const dialog = within(await screen.findByRole('dialog'));
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }));
    expect(await dialog.findByText('Enter a name.')).toBeInTheDocument();
    await userEvent.type(dialog.getByRole('textbox', { name: 'Name' }), 'Next up{Enter}');

    expect(await screen.findByRole('button', { name: 'Saved views, Next up open' })).toBeInTheDocument();
    expect(api.to('POST /saved-views')[0]?.body).toMatchObject({
      name: 'Next up',
      sort: '-priority',
      filter: { status: ['Open'], assignee: ['me'], dueSoon: true },
    });
    expect(router.state.location.search).toBe(
      '?saved=v9&view=mine&status=Open&dueSoon=true&sort=-priority&page=2',
    );
  });

  it('are opened, changed and updated', async () => {
    const api = stubTicketApi({
      ...tickets,
      'GET /saved-views': () => Response.json([urgent]),
      'PUT /saved-views/v1': ({ body }) => Response.json({ id: 'v1', ...(body as object) }),
    });
    const { router } = renderApp('/tickets?status=New');

    await openMenu();
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Urgent' }));
    await waitFor(() => {
      expect(router.state.location.search).toBe('?saved=v1&view=unassigned&priority=Critical&sort=dueAt');
    });
    // The address changes a moment before the page is drawn again.
    expect(await screen.findByRole('button', { name: 'Saved views, Urgent open' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Overdue' }));
    expect(await screen.findByText('changed')).toBeInTheDocument();
    await openMenu(/^Saved views, Urgent/);
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Update “Urgent”' }));

    await waitFor(() => {
      expect(screen.queryByText('changed')).not.toBeInTheDocument();
    });
    expect(api.to('PUT /saved-views/v1')[0]?.body).toMatchObject({
      name: 'Urgent',
      sort: 'dueAt',
      filter: { priority: ['Critical'], assignee: ['none'], overdue: true },
    });
  });

  it('say when a name is taken', async () => {
    stubTicketApi({
      ...tickets,
      'GET /saved-views': () => Response.json([urgent]),
      'PUT /saved-views/v1': () =>
        problem(400, 'validation', 'Check the highlighted fields', {
          name: ['You already have a view with this name.'],
        }),
    });
    renderApp('/tickets?saved=v1&view=unassigned&priority=Critical&sort=dueAt');

    await openMenu(/^Saved views, Urgent/);
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Rename…' }));
    const name = within(await screen.findByRole('dialog')).getByRole('textbox', { name: 'Name' });
    expect(name).toHaveValue('Urgent');
    await userEvent.type(name, ' 2{Enter}');

    expect(await screen.findByText('You already have a view with this name.')).toBeInTheDocument();
  });

  it('that are no longer valid can only be deleted, and spare the list', async () => {
    const views = [{ id: 'old', name: 'Escalated', filter: null, sort: null }, urgent];
    const api = stubTicketApi({
      ...tickets,
      'GET /saved-views': () => Response.json(views),
      'DELETE /saved-views/old': () => {
        views.shift();
        return new Response(null, { status: 204 });
      },
    });
    const { router } = renderApp('/tickets?status=New');
    await screen.findByRole('row', { name: /Laptop/ });

    await openMenu();
    await userEvent.click(await screen.findByRole('menuitem', { name: /Escalated/ }));
    const question = within(await screen.findByRole('alertdialog'));
    expect(question.getByText(/filters that no longer exist/)).toBeInTheDocument();
    await userEvent.click(question.getByRole('button', { name: 'Delete view' }));

    await waitFor(() => {
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    });
    expect(api.to('DELETE /saved-views/old')).toHaveLength(1);
    expect(router.state.location.search).toBe('?status=New');
    await openMenu();
    expect((await screen.findAllByRole('menuitem')).map((item) => item.textContent)).toEqual([
      'Urgent',
      'Save this view…',
    ]);
  });
});
