import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { problem, renderApp, signedIn, stubFetch } from '@/test/render-app';
import { agent, listItem, page, stubTicketApi, ticket } from '@/test/ticket-data';

const list = 'GET /tickets';
const found = [
  listItem({ id: 't1', subject: 'Printer is on fire' }),
  listItem({ id: 't2', subject: 'Printer is slow' }),
];

/** Pages below the dialog ask for tickets as well, but only the search asks for eight. */
const isSearch = (query: URLSearchParams) => query.get('pageSize') === '8';

function open(answer: (text: string | null) => Response | Promise<Response>) {
  const api = stubTicketApi({
    [list]: ({ query }) => (isSearch(query) ? answer(query.get('search')) : page([listItem()])),
    'GET /tickets/t2': () => Response.json({ ...ticket, id: 't2', subject: 'Printer is slow' }),
  });
  return { ...renderApp('/tickets'), searches: () => api.to(list).filter(({ query }) => isSearch(query)) };
}

async function openWithKeyboard() {
  await screen.findByRole('row', { name: /Laptop/ });
  await userEvent.keyboard('{Control>}k{/Control}');
  return screen.findByRole('combobox', { name: 'Search all tickets' });
}

describe('Global search', () => {
  it('works without a mouse from every page', async () => {
    const { router, searches } = open(() => page(found, 14));
    const field = await openWithKeyboard();
    expect(field).toHaveFocus();

    await userEvent.type(field, 'printer');
    await screen.findByRole('option', { name: /on fire/ });
    const options = screen.getAllByRole('option');
    expect(options.map((option) => option.textContent)).toEqual([
      expect.stringContaining('Printer is on fire'),
      expect.stringContaining('Printer is slow'),
      'Show all 14 in the list',
    ]);
    expect(searches().map(({ query }) => query.toString())).toEqual(['search=printer&pageSize=8']);
    expect(field).toHaveAttribute('aria-activedescendant', options[0]?.id);

    await userEvent.keyboard('{ArrowDown}');
    expect(field).toHaveAttribute('aria-activedescendant', options[1]?.id);
    await userEvent.keyboard('{Enter}');

    await waitFor(() => {
      expect(router.state.location.pathname).toBe('/tickets/t2');
    });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('leads to the list with every result', async () => {
    const { router } = open(() => page(found, 14));
    await userEvent.type(await openWithKeyboard(), ' printer ');

    await userEvent.click(await screen.findByRole('option', { name: 'Show all 14 in the list' }));

    await waitFor(() => {
      expect(router.state.location.search).toBe('?search=printer');
    });
  });

  it('never opens a result of an earlier text', async () => {
    const { router } = open((text) =>
      text === 'printer' ? page(found) : new Promise<Response>(() => undefined),
    );
    const field = await openWithKeyboard();
    await userEvent.type(field, 'printer');
    await screen.findByRole('option', { name: /on fire/ });

    await userEvent.type(field, 's{Enter}');

    await waitFor(() => {
      expect(router.state.location.search).toBe('?search=printers');
    });
  });

  it('cancels a request that is out of date', async () => {
    const signals = new Map<string | null, AbortSignal | null | undefined>();
    stubFetch(
      signedIn((url, init) => {
        const query = new URL(url, 'http://localhost').searchParams;
        if (!isSearch(query)) return url.includes('/tickets?') ? page([listItem()]) : Response.json([]);
        signals.set(query.get('search'), init.signal);
        return new Promise<Response>((_, reject) => {
          init.signal?.addEventListener('abort', () => {
            reject(new DOMException('Aborted', 'AbortError'));
          });
        });
      }, agent),
    );
    renderApp('/tickets');
    const field = await openWithKeyboard();

    await userEvent.type(field, 'print');
    await waitFor(() => {
      expect(signals.has('print')).toBe(true);
    });
    await userEvent.type(field, 'er');
    await waitFor(() => {
      expect(signals.has('printer')).toBe(true);
    });

    expect(signals.get('print')?.aborted).toBe(true);
    expect(signals.get('printer')?.aborted).toBe(false);
    await userEvent.keyboard('{Escape}');
    await waitFor(() => {
      expect(signals.get('printer')?.aborted).toBe(true);
    });
  });

  it('says when nothing matches and when the search fails', async () => {
    let isBroken = false;
    open(() => (isBroken ? problem(403, 'auth.forbidden', 'You cannot do this') : page([])));
    const field = await openWithKeyboard();
    const dialog = within(screen.getByRole('dialog'));

    await userEvent.type(field, 'unicorn');
    await waitFor(() => {
      expect(dialog.getByRole('status')).toHaveTextContent('No ticket matches.');
    });
    isBroken = true;
    await userEvent.type(field, 's');
    await waitFor(() => {
      expect(dialog.getByRole('status')).toHaveTextContent('You cannot do this.');
    });
  });
});
