import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { problem, renderApp, testUser } from '@/test/render-app';
import { stubTicketApi, ticket } from '@/test/ticket-data';

const create = 'POST /tickets';
const created = { ...ticket, id: 'ticket-9', number: 'NEX-000200' };
const detail = { 'GET /tickets/ticket-9': () => Response.json(created) };

async function describeRequest(department = 'IT Support') {
  await userEvent.type(await screen.findByLabelText('Subject'), ' New monitor ');
  await userEvent.type(screen.getByLabelText('Description'), 'The old one flickers.');
  await screen.findByRole('option', { name: department });
  await userEvent.selectOptions(screen.getByLabelText('Department'), department);
}

describe('Creating a ticket', () => {
  it('sends the request once and opens the new ticket', async () => {
    const api = stubTicketApi(
      { [create]: () => Response.json(created, { status: 201 }), ...detail },
      testUser,
    );
    const { router } = renderApp('/tickets/new');
    await describeRequest('Finance');
    await userEvent.selectOptions(screen.getByLabelText('Category'), 'Invoices');

    await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));

    expect(await screen.findByText('NEX-000200 was created.')).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/tickets/ticket-9');
    const calls = api.to(create);
    expect(calls).toHaveLength(1);
    expect(calls[0]?.body).toEqual({
      subject: 'New monitor',
      description: 'The old one flickers.',
      departmentId: 'dep-fin',
      categoryId: 'cat-inv',
      priority: 'Medium',
    });
  });

  it('checks the fields before sending', async () => {
    const api = stubTicketApi({}, testUser);
    renderApp('/tickets/new');

    await userEvent.click(await screen.findByRole('button', { name: 'Create ticket' }));

    expect(screen.getByLabelText('Subject')).toHaveAccessibleDescription('Enter a subject.');
    expect(screen.getByLabelText('Department')).toHaveAccessibleDescription('Choose a department.');
    expect(api.to(create)).toHaveLength(0);
  });

  it('repeats a lost request under the same key, and uses a new key for other content', async () => {
    let failures = 3;
    const api = stubTicketApi({
      [create]: () =>
        failures-- > 0
          ? problem(503, 'server.unavailable', 'NEXUS is unavailable')
          : Response.json(created, { status: 201 }),
      ...detail,
    });
    renderApp('/tickets/new');
    await describeRequest();
    await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('NEXUS is unavailable');

    await userEvent.type(screen.getByLabelText('Subject'), ' please');
    await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));
    await screen.findByText('NEX-000200 was created.');

    const keys = api.to(create).map(({ headers }) => headers.get('Idempotency-Key'));
    expect(keys.length).toBeGreaterThan(2);
    expect(new Set(keys.slice(0, -1)).size).toBe(1);
    expect(keys.at(-1)).not.toBe(keys[0]);
  });

  it('puts a message from the server next to its field', async () => {
    stubTicketApi({
      [create]: () => problem(400, 'validation', 'Invalid', { subject: ['This subject is not allowed.'] }),
    });
    renderApp('/tickets/new');
    await describeRequest();

    await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));

    await waitFor(() => {
      expect(screen.getByLabelText('Subject')).toHaveAccessibleDescription('This subject is not allowed.');
    });
  });

  it('offers planning only in a department where the user works, and sends none of it elsewhere', async () => {
    const api = stubTicketApi({ [create]: () => Response.json(created, { status: 201 }), ...detail });
    renderApp('/tickets/new');
    await describeRequest();
    await screen.findByRole('option', { name: 'Priya Nair' });
    await userEvent.selectOptions(screen.getByLabelText('Assignee'), 'Priya Nair');
    await userEvent.type(screen.getByLabelText('Tags'), 'vpn{Enter}');

    await userEvent.selectOptions(screen.getByLabelText('Department'), 'Finance');
    expect(screen.queryByLabelText('Assignee')).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));
    await screen.findByText('NEX-000200 was created.');

    expect(Object.keys(api.to(create)[0]?.body as object).toSorted()).toEqual([
      'departmentId',
      'description',
      'priority',
      'subject',
    ]);
  });

  it('refuses unsuitable files at once, and reports a file that the server refused', async () => {
    const api = stubTicketApi({
      [create]: () => Response.json(created, { status: 201 }),
      'POST /tickets/ticket-9/attachments': () =>
        problem(400, 'validation', 'Invalid', { file: ['The content does not match a PDF file.'] }),
      ...detail,
    });
    renderApp('/tickets/new');
    await describeRequest();
    const user = userEvent.setup({ applyAccept: false });
    await user.upload(screen.getByLabelText('Files to attach'), [
      new File(['x'], 'tool.exe'),
      new File(['x'], 'scan.pdf'),
    ]);
    expect(screen.getByRole('alert')).toHaveTextContent('tool.exe: This kind of file cannot be attached.');

    await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));

    expect(
      await screen.findByText(/scan\.pdf was not attached: The content does not match a PDF file\./),
    ).toBeInTheDocument();
    expect(api.to('POST /tickets/ticket-9/attachments')).toHaveLength(1);
  });

  describe('suggests help articles', () => {
    const suggest = 'GET /articles/suggestions';
    const found = [
      { id: 'a-1', title: 'New monitors' },
      { id: 'a-2', title: 'Monitor stays black' },
    ];

    it('for the subject once typing pauses, in a new tab and after the form', async () => {
      const api = stubTicketApi({ [suggest]: () => Response.json(found) }, testUser);
      renderApp('/tickets/new');
      const subject = await screen.findByLabelText('Subject');
      await userEvent.type(subject, 'Ne');
      await userEvent.type(subject, 'w monitor');

      const link = await screen.findByRole('link', { name: /^New monitors ?\(opens in a new tab\)$/ });
      expect(link).toHaveAttribute('href', '/knowledge/a-1');
      expect(link).toHaveAttribute('target', '_blank');
      expect(screen.getByText(/^2 help articles may answer this already/)).toHaveRole('status');
      expect(api.to(suggest).map(({ query }) => query.get('subject'))).toEqual(['New monitor']);

      // The way from the subject to the description is as short as before.
      expect(subject).toHaveFocus();
      await userEvent.tab();
      expect(screen.getByLabelText('Description')).toHaveFocus();

      await userEvent.clear(subject);
      await waitFor(() => {
        expect(screen.queryByRole('link', { name: /New monitors/ })).not.toBeInTheDocument();
      });
    });

    it.each([
      ['fail', () => problem(500, 'server.error', 'Broken')],
      ['never answer', () => new Promise<Response>(() => undefined)],
    ])('and creates the ticket all the same when they %s', async (_, answer) => {
      const api = stubTicketApi({
        [suggest]: answer,
        [create]: () => Response.json(created, { status: 201 }),
        ...detail,
      });
      renderApp('/tickets/new');
      await describeRequest();
      await waitFor(() => {
        expect(api.to(suggest)).toHaveLength(1);
      });
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();

      await userEvent.click(screen.getByRole('button', { name: 'Create ticket' }));

      expect(await screen.findByText('NEX-000200 was created.')).toBeInTheDocument();
      expect(api.to(suggest)).toHaveLength(1);
    });
  });
});
