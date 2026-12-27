import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { renderApp } from '@/test/render-app';
import { clock } from '@/test/sla-data';
import { listItem, page, stubTicketApi } from '@/test/ticket-data';

const list = 'GET /tickets';

const headings = () =>
  screen
    .getAllByRole('columnheader')
    .map((cell) => cell.textContent)
    .filter((name) => name !== 'Select all on this page');

async function open() {
  stubTicketApi({ [list]: () => page([listItem({ team: { id: 'team-desk', name: 'Service Desk' } })]) });
  renderApp('/tickets');
  await screen.findByRole('row', { name: /Laptop/ });
}

const openMenu = () => userEvent.click(screen.getByRole('button', { name: 'Columns' }));
const layout = () =>
  JSON.parse(localStorage.getItem('nexus.table.tickets') ?? '{}') as Record<string, unknown>;

describe('Columns of the ticket list', () => {
  it('can be hidden, shown and moved, and stay that way', async () => {
    await open();
    expect(headings()).toEqual([
      'Ticket',
      'Status',
      'Priority',
      'SLA',
      'Requester',
      'Assignee',
      'Department',
      'Due',
      'Updated',
    ]);

    await openMenu();
    await userEvent.click(screen.getByRole('checkbox', { name: 'Requester' }));
    await userEvent.click(screen.getByRole('checkbox', { name: 'Created' }));
    await userEvent.click(screen.getByRole('button', { name: 'Move Due up' }));
    await userEvent.keyboard('{Enter}');

    const arranged = 'Ticket Status Priority SLA Due Assignee Department Created Updated'.split(' ');
    expect(headings()).toEqual(arranged);
    expect(screen.getByText('Due is now number 5 of 9.')).toBeInTheDocument();
    expect(layout()).toMatchObject({ visibility: { requester: false, createdAt: true } });
  });

  it('open as they were left', async () => {
    localStorage.setItem(
      'nexus.table.tickets',
      JSON.stringify({
        visibility: { status: false },
        order: 'updatedAt gone status priority requester assignee department dueAt createdAt'.split(' '),
        sizing: { priority: 200 },
      }),
    );
    await open();

    // A column that is newer than the stored order takes the place it has by default.
    expect(headings()).toEqual([
      'Ticket',
      'Updated',
      'SLA',
      'Priority',
      'Requester',
      'Assignee',
      'Department',
      'Due',
    ]);
    await openMenu();
    await userEvent.click(screen.getByRole('button', { name: 'Reset columns' }));
    expect(headings()).toHaveLength(9);
    expect(layout()).toEqual({ visibility: {}, order: [], sizing: {} });
  });

  it('ignore a stored layout that makes no sense', async () => {
    localStorage.setItem('nexus.table.tickets', '{"visibility":7,"order":{},"sizing":{"status":-5}}');
    await open();

    expect(headings()).toHaveLength(9);
  });

  it('are resized with the keyboard and with the mouse', async () => {
    await open();
    await openMenu();
    await userEvent.click(screen.getByRole('button', { name: 'Make Priority wider' }));
    expect(screen.getByText('Priority is now 124 pixels wide.')).toBeInTheDocument();
    await userEvent.keyboard('{Escape}');

    fireEvent.mouseDown(screen.getByTestId('resize-priority'), { clientX: 500 });
    fireEvent.mouseMove(document, { clientX: 460 });
    fireEvent.mouseUp(document, { clientX: 460 });

    await waitFor(() => {
      expect(layout()).toMatchObject({ sizing: { priority: 164 } });
    });
  });

  it('give way when there is no room, unless somebody asked for them', async () => {
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(800);
    await open();

    expect(headings()).toEqual(['Ticket', 'Status', 'Priority', 'Assignee']);
    const row = screen.getByRole('row', { name: /Laptop/ });
    expect(within(row).getByText('IT Support')).toBeInTheDocument();
    await openMenu();
    await userEvent.click(screen.getByRole('checkbox', { name: 'Department' }));

    expect(headings()).toEqual(['Ticket', 'Status', 'Priority', 'Assignee', 'Department']);
  });

  it('become one block for each ticket on a phone', async () => {
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(358);
    await open();

    expect(headings()).toEqual(['Ticket']);
    const row = screen.getByRole('row', { name: /Laptop/ });
    for (const text of ['NEX-000128', 'IT Support', 'Open', 'High']) {
      expect(within(row).getByText(text)).toBeInTheDocument();
    }
    expect(within(row).getByRole('checkbox', { name: 'Select NEX-000128' })).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Sort by' })).toHaveValue('-updatedAt');
    expect(screen.queryByRole('button', { name: 'Columns' })).not.toBeInTheDocument();
  });

  it('keep the countdown on a phone, with the target it belongs to', async () => {
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(358);
    stubTicketApi({ [list]: () => page([listItem({ sla: clock(80) })]) });
    renderApp('/tickets');

    const row = await screen.findByRole('row', { name: /Laptop/ });
    expect(row).toHaveTextContent('On track, resolution:1 h 20 min left');
  });
});
