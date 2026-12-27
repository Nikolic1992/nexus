import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { endSession } from '@/features/auth/session';
import { renderApp } from '@/test/render-app';
import { stubTicketApi, ticket } from '@/test/ticket-data';

const detail = { [`GET /tickets/${ticket.id}`]: () => Response.json(ticket) };

/** What the browser does when the tab is closed. It asks when the page has objected. */
function closesTabFreely() {
  return window.dispatchEvent(new Event('beforeunload', { cancelable: true }));
}

describe('Leaving a form', () => {
  it('asks nothing while there is nothing to lose', async () => {
    stubTicketApi(detail);
    const { router } = renderApp('/tickets/new');
    await screen.findByLabelText('Subject');

    expect(closesTabFreely()).toBe(true);
    await userEvent.click(screen.getByRole('link', { name: 'Cancel' }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe('/tickets');
    });
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  });

  it('asks before it loses what was written, and keeps it for those who stay', async () => {
    stubTicketApi(detail);
    const { router } = renderApp('/tickets/new');
    await userEvent.type(await screen.findByLabelText('Subject'), 'Printer');
    expect(closesTabFreely()).toBe(false);

    await userEvent.click(screen.getByRole('link', { name: 'Cancel' }));
    expect(await screen.findByRole('alertdialog')).toHaveAccessibleDescription(/will be lost/);
    await userEvent.click(screen.getByRole('button', { name: 'Stay' }));

    expect(router.state.location.pathname).toBe('/tickets/new');
    expect(screen.getByLabelText('Subject')).toHaveValue('Printer');
    expect(screen.getByRole('link', { name: 'Cancel' })).toHaveFocus();

    await userEvent.click(screen.getByRole('link', { name: 'Cancel' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Leave' }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe('/tickets');
      expect(closesTabFreely()).toBe(true);
    });
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  });

  it('counts a chosen file, too', async () => {
    stubTicketApi(detail);
    renderApp(`/tickets/${ticket.id}`);
    await userEvent.upload(
      await screen.findByLabelText('Files to attach'),
      new File(['x'], 'photo.png', { type: 'image/png' }),
    );

    await userEvent.click(screen.getByRole('link', { name: 'Queues' }));

    expect(await screen.findByRole('alertdialog')).toHaveTextContent('Your reply will be lost.');
  });

  it('does not stand in the way of a session that has ended', async () => {
    stubTicketApi(detail);
    const { router, queryClient } = renderApp('/tickets/new');
    await userEvent.type(await screen.findByLabelText('Subject'), 'Printer');

    act(() => {
      endSession(queryClient, { expired: true });
    });

    expect(await screen.findByRole('button', { name: 'Sign in' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/sign-in');
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  });
});
