import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { renderApp } from '@/test/render-app';
import { page, stubTicketApi } from '@/test/ticket-data';

const hannah = {
  id: '0197f3a0-0000-7000-8000-00000000f001',
  displayName: 'Hannah Fischer',
  email: 'hannah@nexus.example',
  isActive: false,
  openTickets: 2,
  tickets: 11,
  lastRequestAt: '2027-01-04T08:00:00Z',
};

describe('Requesters', () => {
  it('lead to their tickets, and are searched by the server', async () => {
    const api = stubTicketApi({ 'GET /customers': () => page([hannah]) });
    renderApp('/customers');

    const open = await screen.findByRole('link', { name: /open tickets of Hannah Fischer/ });
    expect(open.getAttribute('href')).toContain(`requester=${hannah.id}`);
    expect(open.getAttribute('href')).toContain('status=New');
    expect(screen.getByText('Deactivated')).toBeInTheDocument();
    expect(api.to('GET /customers')[0]?.query.toString()).toBe('page=1&pageSize=25&sort=-lastRequestAt');

    await userEvent.type(screen.getByRole('searchbox', { name: 'Search requesters' }), 'hann');

    await waitFor(() => {
      expect(api.to('GET /customers').at(-1)?.query.get('search')).toBe('hann');
    });
  });

  it('narrow the ticket list to one person, which a chip says and takes back', async () => {
    const api = stubTicketApi({ 'GET /tickets': () => page([]) });
    const { router } = renderApp(`/tickets?requester=${hannah.id}`);

    const chip = await screen.findByRole('button', { name: /^Remove filter/ });
    expect(api.to('GET /tickets')[0]?.query.get('requester')).toBe(hannah.id);
    await userEvent.click(chip);

    await waitFor(() => {
      expect(router.state.location.search).toBe('');
    });
  });
});
