import { screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { problem, renderApp } from '@/test/render-app';
import { stubTicketApi } from '@/test/ticket-data';

const queues = 'GET /queues';
const department = { id: 'dep-it', name: 'IT Support' };
const waiting = {
  department,
  team: null,
  open: 4,
  unassigned: 4,
  overdue: 1,
  urgent: 0,
  waitingSince: '2027-01-04T08:00:00Z',
};
const desk = {
  ...waiting,
  team: { id: 'team-desk', name: 'Service Desk' },
  unassigned: 0,
  waitingSince: null,
};
const unfinished =
  'status=New&status=Open&status=Reopened&status=InProgress&status=PendingCustomer&status=PendingInternal';

describe('Queues', () => {
  it('lead to the tickets that they count', async () => {
    stubTicketApi({ [queues]: () => Response.json([waiting, desk]) });
    renderApp('/queues');

    const row = within(await screen.findByRole('row', { name: /^No team yet/ }));
    const link = (name: string) => row.getByRole('link', { name });
    expect(link('No team yet')).toHaveAttribute(
      'href',
      `/tickets?${unfinished}&departmentId=dep-it&teamId=none`,
    );
    expect(link('4 unassigned in IT Support, no team')).toHaveAttribute(
      'href',
      `/tickets?${unfinished}&departmentId=dep-it&teamId=none&assignee=none`,
    );
    expect(link('1 overdue in IT Support, no team')).toHaveAttribute(
      'href',
      '/tickets?departmentId=dep-it&teamId=none&overdue=true',
    );
    const team = within(screen.getByRole('row', { name: /^Service Desk/ }));
    expect(team.getByRole('link', { name: 'Service Desk' })).toHaveAttribute(
      'href',
      `/tickets?${unfinished}&teamId=team-desk`,
    );
    expect(team.queryByRole('link', { name: /unassigned/ })).not.toBeInTheDocument();
    // Nothing can be done with a queue, so there is nothing to select or sort.
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Open' })).toBeInTheDocument();
  });

  it('keep their numbers on a phone', async () => {
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(358);
    stubTicketApi({ [queues]: () => Response.json([waiting]) });
    renderApp('/queues');

    const row = within(await screen.findByRole('row', { name: /^No team yet/ }));
    expect(row.getByRole('link', { name: '4 open in IT Support, no team' })).toBeInTheDocument();
    expect(screen.getAllByRole('columnheader')).toHaveLength(1);
  });

  it('explain why there are none, and what went wrong', async () => {
    stubTicketApi({ [queues]: () => Response.json([]) });
    renderApp('/queues');
    expect(await screen.findByRole('heading', { name: 'You have no queues' })).toBeInTheDocument();

    stubTicketApi({ [queues]: () => problem(403, 'auth.forbidden', 'You cannot do this') });
    renderApp('/queues');
    expect(await screen.findByRole('alert')).toHaveTextContent('You cannot do this');
  });
});
