import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { renderApp } from '@/test/render-app';
import { listItem, page, stubTicketApi, ticket } from '@/test/ticket-data';

function openList() {
  stubTicketApi({
    'GET /tickets': () => page([listItem({ id: ticket.id })]),
    [`GET /tickets/${ticket.id}`]: () => Response.json(ticket),
  });
  return renderApp('/tickets');
}

function scrollTo(position: number) {
  const main = screen.getByRole('main');
  main.scrollTop = position;
  main.dispatchEvent(new Event('scroll'));
}

describe('Going to another page', () => {
  it('starts at its top, and coming back returns to where somebody was', async () => {
    const { router } = openList();
    const row = await screen.findByRole('link', { name: new RegExp(ticket.subject) });
    scrollTo(700);

    await userEvent.click(row);
    expect(await screen.findByRole('heading', { name: ticket.subject, level: 1 })).toBeInTheDocument();
    expect(screen.getByRole('main').scrollTop).toBe(0);

    await router.navigate(-1);
    expect(await screen.findByRole('heading', { name: 'Tickets', level: 1 })).toBeInTheDocument();
    expect(screen.getByRole('main').scrollTop).toBe(700);
  });

  it('leaves the page where it is when only a filter changes', async () => {
    const { router } = openList();
    await screen.findByRole('link', { name: new RegExp(ticket.subject) });
    scrollTo(300);

    await router.navigate('/tickets?priority=High');

    expect(screen.getByRole('main').scrollTop).toBe(300);
  });

  it('reads out the title, and lets the keyboard go on from the page', async () => {
    openList();
    await userEvent.click(await screen.findByRole('link', { name: new RegExp(ticket.subject) }));

    await waitFor(() => {
      expect(screen.getAllByRole('status').map((status) => status.textContent)).toContainEqual(
        expect.stringContaining(ticket.subject),
      );
    });
    expect(screen.getByRole('main')).toHaveFocus();
  });
});
