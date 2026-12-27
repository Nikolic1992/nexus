import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { renderApp, signedIn, stubFetch, testUser } from '@/test/render-app';
import { listItem, page, stubTicketApi } from '@/test/ticket-data';

describe('Application shell', () => {
  beforeEach(() => {
    stubFetch(signedIn(() => new Promise<Response>(() => undefined)));
  });

  it('marks the current page in the navigation', async () => {
    renderApp('/system/status');

    expect(await screen.findByRole('link', { name: 'System status' })).toHaveAttribute(
      'aria-current',
      'page',
    );
  });

  it('collapses with the keyboard and keeps every destination named', async () => {
    renderApp('/system/status');
    const toggle = await screen.findByRole('button', { name: 'Collapse sidebar' });

    await userEvent.keyboard('{Control>}b{/Control}');

    expect(toggle).toHaveAttribute('aria-pressed', 'true');
    expect(localStorage.getItem('nexus.sidebar-collapsed')).toBe('true');
    expect(screen.getByRole('link', { name: 'System status' })).toBeInTheDocument();
  });

  it('switches theme and remembers the choice', async () => {
    renderApp('/system/status');

    await userEvent.click(await screen.findByRole('button', { name: /^Theme/ }));
    await userEvent.click(await screen.findByRole('menuitemradio', { name: 'Dark' }));

    expect(document.documentElement).toHaveClass('dark');
    expect(localStorage.getItem('nexus.theme')).toBe('dark');
  });

  it('leads staff to their work, all tickets and the queues, and says which of them is open', async () => {
    stubTicketApi({ 'GET /tickets': () => page([listItem()]) });
    const { router } = renderApp('/tickets?view=mine');

    expect(await screen.findByRole('heading', { name: 'My work', level: 1 })).toBeInTheDocument();
    const navigation = within(screen.getByRole('navigation', { name: 'Main' }));
    expect(navigation.getAllByRole('link').map((link) => link.textContent)).toEqual(
      expect.arrayContaining(['Overview', 'My work', 'All tickets', 'Queues', 'System status']),
    );
    expect(navigation.getByRole('link', { current: 'page' })).toHaveTextContent('My work');
    expect(screen.getByRole('navigation', { name: 'Breadcrumb' })).toHaveTextContent('My work');

    await userEvent.click(navigation.getByRole('link', { name: 'All tickets' }));

    expect(await screen.findByRole('heading', { name: 'Tickets', level: 1 })).toBeInTheDocument();
    expect(router.state.location.search).toBe('');
    expect(navigation.getByRole('link', { current: 'page' })).toHaveTextContent('All tickets');
  });

  it('offers a requester their tickets, and no queues', async () => {
    stubTicketApi({ 'GET /tickets': () => page([listItem()]) }, testUser);
    renderApp('/tickets');

    expect(await screen.findByRole('heading', { name: 'My tickets', level: 1 })).toBeInTheDocument();
    const navigation = within(screen.getByRole('navigation', { name: 'Main' }));
    expect(navigation.getByRole('link', { current: 'page' })).toHaveTextContent('My tickets');
    expect(navigation.queryByRole('link', { name: 'Queues' })).not.toBeInTheDocument();
  });

  it('offers a way back from an unknown address', async () => {
    renderApp('/no-such-page');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Go to the start page' })).toHaveAttribute('href', '/');
    // Still the application around it, so that every other page is one click away.
    expect(screen.getByRole('navigation', { name: 'Main' })).toBeInTheDocument();
    expect(document.title).toBe('Page not found · NEXUS');
  });

  it('names the pages that are not in the navigation', async () => {
    renderApp('/notifications');

    expect(await screen.findByRole('navigation', { name: 'Breadcrumb' })).toHaveTextContent('Notifications');
  });
});
