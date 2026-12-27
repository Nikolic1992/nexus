import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { AuditEntry, FailedWork } from '@/features/operations/schemas/operations.schemas';
import { superAdmin } from '@/test/administration-data';
import { problem, renderApp } from '@/test/render-app';
import { page, stubTicketApi } from '@/test/ticket-data';
import { headlineOf, valueText } from '../audit-text';

const PRIYA = '0197f3a0-0000-7000-8000-00000000a001';
const AGENT_ROLE = '0197f3a0-0000-7000-8000-00000000b001';

const entry: AuditEntry = {
  id: 'entry-1',
  occurredAt: '2027-01-04T08:00:00Z',
  actor: { id: PRIYA, displayName: 'Priya Nair' },
  action: 'role.changed',
  entityType: 'Role',
  entityId: AGENT_ROLE,
  entityName: 'Agent',
  changes: [{ field: 'permission', from: null, to: 'tickets.delete' }],
};

const work: FailedWork = {
  id: 'work-1',
  queue: 'OutboxMessage',
  type: 'ticket.comment_added',
  ticket: { id: 'ticket-1', number: 'NEX-000128', subject: 'Laptop does not start' },
  lastError: 'NpgsqlException',
  occurredAt: '2027-01-04T08:00:00Z',
  failedAt: '2027-01-04T10:00:00Z',
};

const press = async (name: string | RegExp) => userEvent.click(await screen.findByRole('button', { name }));

describe('Audit log', () => {
  function open(path = '/admin/audit-log', shown = entry) {
    const api = stubTicketApi({ 'GET /admin/audit-log': () => page([shown]) }, superAdmin);
    return { api, ...renderApp(path) };
  }

  it('says who changed what, in words', async () => {
    open();

    const row = await screen.findByRole('row', { name: /Priya Nair/ });
    expect(row).toHaveTextContent('Priya Nairchanged the permissions ofAgent');
    expect(row).toHaveTextContent('Permission: Delete tickets');
  });

  it('says that a long text was changed, which it does not keep', async () => {
    open('/admin/audit-log', {
      ...entry,
      action: 'article.changed',
      entityType: 'Article',
      entityName: 'Reset a password',
      changes: [
        { field: 'body', from: null, to: null },
        { field: 'category', from: 'Hardware', to: null },
      ],
    });

    const row = await screen.findByRole('row', { name: /Priya Nair/ });
    expect(row).toHaveTextContent('changed the help articleReset a password');
    expect(row).toHaveTextContent('Text: changed');
    expect(row).toHaveTextContent('Category: Hardware removed');
  });

  it('is narrowed to a person and a record from its rows, and widened again', async () => {
    const { api, router } = open();
    const last = () => api.to('GET /admin/audit-log').at(-1)?.query.toString();

    await press('Show only what Priya Nair did');
    await waitFor(() => {
      expect(last()).toBe(`page=1&pageSize=25&actor=${PRIYA}`);
    });
    await press('Show only Agent');
    await waitFor(() => {
      expect(last()).toBe(`page=1&pageSize=25&entityId=${AGENT_ROLE}&actor=${PRIYA}`);
    });
    await press(/By Priya Nair/);
    await waitFor(() => {
      expect(router.state.location.search).toBe(`?entity=${AGENT_ROLE}`);
    });
  });

  it('is filtered by days, and drops what the server would refuse', async () => {
    const { api } = open('/admin/audit-log?entityType=Role&entityType=Secret&actor=me&from=0002-01-31');
    await screen.findByRole('row', { name: /Priya Nair/ });
    expect(api.to('GET /admin/audit-log')[0]?.query.toString()).toBe('page=1&pageSize=25&entityType=Role');

    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2027-01-04' } });

    await waitFor(() => {
      expect(api.to('GET /admin/audit-log').at(-1)?.query.get('from')).toBe('2027-01-04');
    });
  });

  it('has words for actions that it does not know yet', () => {
    expect(headlineOf({ action: 'department.created', entityType: 'Department' })).toBe(
      'created the department',
    );
    expect(headlineOf({ action: 'thing.was_moved', entityType: 'Thing' })).toBe('was moved the Thing');
    expect(valueText('role', 'SuperAdmin')).toBe('Super admin');
  });
});

describe('Failed work', () => {
  it('is tried again, one by one or a page at a time', async () => {
    const other = { ...work, id: 'work-2', queue: 'AutomationEvent', type: 'SlaBreached', ticket: null };
    let items: FailedWork[] = [work, other];
    const api = stubTicketApi(
      {
        'GET /admin/failed-work': () => page(items),
        'POST /admin/failed-work/retry': ({ body }) => {
          const { ids } = body as { ids: string[] };
          items = items.filter(({ id }) => !ids.includes(id));
          return Response.json({ retried: ids.length });
        },
      },
      superAdmin,
    );
    renderApp('/admin/failed-work');

    expect(await screen.findAllByText('NpgsqlException')).toHaveLength(2);
    await press('Try all 2 on this page again');

    expect(await screen.findByText(/^2 are being tried again/)).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Nothing has failed' })).toBeInTheDocument();
    expect(api.to('POST /admin/failed-work/retry').map(({ body }) => body)).toEqual([
      { ids: ['work-1', 'work-2'] },
    ]);
  });

  it('says so when it could not be tried again', async () => {
    stubTicketApi(
      {
        'GET /admin/failed-work': () => page([work]),
        'POST /admin/failed-work/retry': () => problem(400, 'odd', 'Something odd happened'),
      },
      superAdmin,
    );
    renderApp('/admin/failed-work');

    await press('Try again: Audit log and notifications, comment added, NEX-000128');

    expect(await screen.findByRole('alert')).toHaveTextContent('That did not work.');
  });
});
