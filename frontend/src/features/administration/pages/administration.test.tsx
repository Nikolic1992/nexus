import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { CurrentUser } from '@/features/auth/schemas/auth.schemas';
import {
  category,
  colleague,
  department,
  manager,
  member,
  roles,
  superAdmin,
  team,
} from '@/test/administration-data';
import { problem, renderApp, testUser } from '@/test/render-app';
import { agent, page, stubTicketApi } from '@/test/ticket-data';

const user = `/users/${colleague.id}`;
const settings = {
  timeZone: 'Europe/Belgrade',
  openTickets: 31,
  version: 6,
  updatedAt: '2027-01-04T08:00:00Z',
};

const lists = {
  'GET /users': () => page([colleague]),
  'GET /roles': () => Response.json(roles),
  'GET /departments/overview': () => page([department]),
  'GET /teams/overview': () => page([team]),
  'GET /categories/overview': () => page([category]),
  'GET /admin/settings': () => Response.json(settings),
};
const noImpact = { openTickets: 0, workflowRules: 0, savedViews: 0, articles: 0 };
const conflict = () => problem(409, 'concurrency.conflict', 'This has changed');

function open(path: string, routes: Parameters<typeof stubTicketApi>[0] = {}, who: CurrentUser = superAdmin) {
  const api = stubTicketApi({ ...lists, ...routes }, who);
  return { api, ...renderApp(path) };
}

const press = async (name: string | RegExp) => userEvent.click(await screen.findByRole('button', { name }));
const dialog = async () => within(await screen.findByRole('dialog'));
const gone = () =>
  waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

describe('The pages of administration', () => {
  const forEverybody = ['/system/status'];
  const forStaff = ['/customers', '/teams', '/departments'];
  const forManagers = ['/reports', '/admin/sla-policies', '/admin/business-hours', '/admin/workflow-rules'];
  const forAdministrators = [
    '/admin/users',
    '/admin/roles',
    '/admin/categories',
    '/admin/settings',
    '/admin/audit-log',
    '/admin/failed-work',
  ];
  const all = [...forStaff, ...forManagers, ...forAdministrators];

  it.each([
    ['a requester', testUser, []],
    ['an agent', agent, forStaff],
    ['a manager', manager, [...forStaff, ...forManagers]],
    ['a super admin', superAdmin, all],
  ])('are offered to %s as far as they may open them', async (_, who, allowed) => {
    open('/system/status', {}, who);

    const navigation = within(await screen.findByRole('navigation', { name: 'Main' }));
    const offered = navigation.getAllByRole('link').map((link) => link.getAttribute('href'));
    expect(offered.filter((path) => [...forEverybody, ...all].includes(path ?? '')).toSorted()).toEqual(
      [...forEverybody, ...allowed].toSorted(),
    );
  });

  it.each([
    ['a requester', testUser, all],
    ['an agent', agent, [...forManagers, ...forAdministrators]],
    ['a manager', manager, forAdministrators],
  ])('are closed to %s by address too', async (_, who, closed) => {
    const api = stubTicketApi(lists, who);

    for (const path of closed) {
      const { router } = renderApp(path);
      expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument();
      router.dispose();
      document.body.replaceChildren();
    }
    expect(api.calls.filter(({ path }) => path !== '/notifications/unread-count')).toEqual([]);
  });
});

describe('Users', () => {
  it('are searched and filtered by the server, with the address to share', async () => {
    const { api, router } = open('/admin/users?role=Agent&role=Emperor&active=true');
    await screen.findByRole('button', { name: 'Priya Nair' });
    expect(api.to('GET /users')[0]?.query.toString()).toBe(
      'page=1&pageSize=25&sort=name&role=Agent&isActive=true',
    );

    await userEvent.type(screen.getByRole('searchbox', { name: 'Search users' }), 'nair');

    await waitFor(() => {
      expect(api.to('GET /users').at(-1)?.query.get('search')).toBe('nair');
    });
    expect(router.state.location.search).toContain('search=nair');
  });

  it('with more access cannot be opened', async () => {
    open('/admin/users', { 'GET /users': () => page([{ ...colleague, mayChange: false }]) });

    expect(await screen.findByText('Priya Nair')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Priya Nair' })).not.toBeInTheDocument();
  });

  it('get another role, among those that this administrator may give', async () => {
    const { api } = open('/admin/users', { [`PUT ${user}`]: () => Response.json(colleague) });

    await press('Priya Nair');
    const editor = await dialog();
    const role = await editor.findByRole('combobox', { name: 'Role' });
    await waitFor(() => {
      expect(
        within(role)
          .getAllByRole('option')
          .map((option) => option.textContent),
      ).toEqual(['Super admin', 'Manager', 'Agent', 'Requester']);
    });
    await userEvent.selectOptions(role, 'Manager');
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    await gone();
    expect(api.to(`PUT ${user}`).map(({ body }) => body)).toEqual([
      { role: 'Manager', isActive: true, version: 5 },
    ]);
  });

  it('are deactivated only after the consequences are on the screen', async () => {
    let count: (impact: Response) => void = () => undefined;
    const { api } = open('/admin/users', {
      [`GET ${user}/impact`]: () =>
        new Promise<Response>((resolve) => {
          count = resolve;
        }),
      [`PUT ${user}`]: () => Response.json({ ...colleague, isActive: false }),
    });

    await press('Priya Nair');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Account is active' }));
    expect(await editor.findByText('Counting what this affects…')).toBeInTheDocument();
    expect(editor.getByRole('button', { name: 'Deactivate account' })).toBeDisabled();

    count(Response.json({ openTickets: 7, workflowRules: 1, savedViews: 0, isLastSuperAdmin: false }));

    const link = await editor.findByRole('link', { name: '7 open tickets' });
    expect(link.getAttribute('href')).toContain(`assignee=${colleague.id}`);
    expect(editor.getByText(/^1 workflow rule can no longer assign/)).toBeInTheDocument();
    expect(editor.queryByText(/saved view/)).not.toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Deactivate account' }));
    await gone();
    expect(api.to(`PUT ${user}`).map(({ body }) => body)).toEqual([
      { role: 'Agent', isActive: false, version: 5 },
    ]);
  });

  it('keep the last super admin, and say why', async () => {
    open('/admin/users', {
      'GET /users': () => page([{ ...colleague, roles: ['SuperAdmin'] }]),
      [`GET ${user}/impact`]: () => Response.json({ ...noImpact, isLastSuperAdmin: true }),
    });

    await press('Priya Nair');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Account is active' }));

    expect(await editor.findByText(/^This is the last active super admin/)).toBeInTheDocument();
    expect(editor.getByRole('button', { name: 'Deactivate account' })).toBeDisabled();
  });

  it('that somebody else changed are replaced only on purpose', async () => {
    const theirs = { ...colleague, roles: ['Manager'], version: 6 };
    const { api } = open('/admin/users', {
      [`GET ${user}`]: () => Response.json(theirs),
      [`PUT ${user}`]: ({ body }) =>
        (body as { version: number }).version === 6 ? Response.json(theirs) : conflict(),
      [`GET ${user}/impact`]: () => Response.json({ ...noImpact, isLastSuperAdmin: false }),
    });

    await press('Priya Nair');
    const editor = await dialog();
    await userEvent.selectOptions(await editor.findByRole('combobox', { name: 'Role' }), 'Requester');
    expect(await editor.findByText('They leave their teams.')).toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    await userEvent.click(await editor.findByRole('button', { name: 'Replace their version' }));

    await gone();
    expect(api.to(`PUT ${user}`).map(({ body }) => (body as { version: number }).version)).toEqual([5, 6]);
  });

  it('show what the server refuses', async () => {
    open('/admin/users', {
      [`PUT ${user}`]: () => problem(403, 'access.above_own', 'You cannot give this role'),
    });

    await press('Priya Nair');
    const editor = await dialog();
    await userEvent.selectOptions(await editor.findByRole('combobox', { name: 'Role' }), 'Manager');
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    expect(await editor.findByRole('alert')).toHaveTextContent('You cannot give this role');
  });
});

describe('Roles', () => {
  it('are compared in a table, and the super admin stays as it is', async () => {
    open('/admin/roles');

    const row = await screen.findByRole('row', { name: /^Delete tickets/ });
    expect(
      within(row)
        .getAllByRole('cell')
        .slice(-5)
        .map((cell) => cell.textContent),
    ).toEqual(expect.arrayContaining(['Yes', '–No']));
    expect(
      screen.queryByRole('button', { name: 'Change permissions of Super admin' }),
    ).not.toBeInTheDocument();
    expect(screen.getByText('Always has every permission')).toBeInTheDocument();
  });

  it('send every permission that they are to have', async () => {
    const { api } = open('/admin/roles', { 'PUT /roles/Agent': () => Response.json(roles[3]) });

    await press('Change permissions of Agent');
    const editor = await dialog();
    expect(editor.getByRole('button', { name: 'Save changes' })).toBeDisabled();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Delete tickets' }));
    await userEvent.click(editor.getByRole('checkbox', { name: 'View tickets' }));
    expect(editor.getByText(/12 people will not see any ticket/)).toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    await gone();
    expect(api.to('PUT /roles/Agent').map(({ body }) => body)).toEqual([
      { permissions: ['tickets.create', 'tickets.update', 'tickets.delete'], version: 3 },
    ]);
  });

  it('cannot be given what this administrator does not have', async () => {
    open(
      '/admin/roles',
      {},
      { ...superAdmin, permissions: superAdmin.permissions.filter((name) => name !== 'tickets.delete') },
    );

    await press('Change permissions of Agent');
    const editor = await dialog();

    expect(editor.getByRole('checkbox', { name: 'Delete tickets' })).toBeDisabled();
    expect(editor.getByRole('checkbox', { name: 'View tickets' })).toBeEnabled();
  });
});

describe('Departments', () => {
  it('are created with a code', async () => {
    const { api } = open('/departments', {
      'POST /departments': () => Response.json(department, { status: 201 }),
    });

    await press('New department');
    const editor = await dialog();
    await userEvent.type(editor.getByRole('textbox', { name: 'Name' }), ' Legal ');
    await userEvent.type(editor.getByRole('textbox', { name: 'Code' }), 'L-1');
    await userEvent.click(editor.getByRole('button', { name: 'Create department' }));
    expect(await editor.findByText('Use letters and digits only.')).toBeInTheDocument();
    await userEvent.type(editor.getByRole('textbox', { name: 'Code' }), '{Backspace}{Backspace}EG');
    await userEvent.click(editor.getByRole('button', { name: 'Create department' }));

    await gone();
    expect(api.to('POST /departments').map(({ body }) => body)).toEqual([
      { key: 'LEG', name: 'Legal', description: null },
    ]);
  });

  it('with unfinished tickets cannot be deactivated', async () => {
    open('/departments', {
      [`GET /departments/${department.id}/impact`]: () =>
        Response.json({
          ...noImpact,
          openTickets: 31,
          people: 9,
          slaPolicies: 1,
          blocker: 'It still has 31 unfinished tickets.',
        }),
    });

    await press('IT Support');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Accepts new tickets' }));

    expect(await editor.findByText(/^It still has 31 unfinished tickets/)).toBeInTheDocument();
    expect(editor.getByRole('button', { name: 'Deactivate department' })).toBeDisabled();
    expect(editor.getByRole('link', { name: 'Show them' }).getAttribute('href')).toContain(
      `departmentId=${department.id}`,
    );
  });

  it('without tickets say what stays behind when they are deactivated', async () => {
    open('/departments', {
      [`GET /departments/${department.id}/impact`]: () =>
        Response.json({ ...noImpact, people: 0, slaPolicies: 0, articles: 2, blocker: null }),
    });

    await press('IT Support');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Accepts new tickets' }));

    expect(
      await editor.findByText(/^2 help articles of this department can still be read/),
    ).toBeInTheDocument();
    expect(editor.getByRole('button', { name: 'Deactivate department' })).toBeEnabled();
  });

  it('are only looked at by those who work in them', async () => {
    open('/departments', {}, agent);

    expect(await screen.findByText('IT Support')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'IT Support' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'New department' })).not.toBeInTheDocument();
  });
});

describe('Teams', () => {
  const members = `/teams/${team.id}/members`;

  it('say who will lose sight of tickets before they are deactivated', async () => {
    const { api } = open('/teams', {
      [`GET /teams/${team.id}/impact`]: () =>
        Response.json({
          ...noImpact,
          peopleLosingDepartment: 4,
          ticketsReleased: 1,
          escalations: 2,
          blocker: null,
        }),
      [`PUT /teams/${team.id}`]: () => Response.json({ ...team, isActive: false }),
    });

    await press('Service Desk');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox', { name: /active|tickets/i }));

    expect(await editor.findByText(/^4 people are in no other team of IT Support/)).toBeInTheDocument();
    expect(editor.getByText(/^2 escalations can no longer/)).toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Deactivate team' }));
    await gone();
    expect(api.to(`PUT /teams/${team.id}`).map(({ body }) => body)).toEqual([
      { name: 'Service Desk', isActive: false, version: 4 },
    ]);
  });

  it('let somebody go only after saying what they lose', async () => {
    const { api } = open('/teams', {
      [`GET ${members}`]: () => page([member]),
      [`GET ${members}/${member.id}/impact`]: () =>
        Response.json({ losesDepartment: true, ticketsReleased: 3 }),
      [`DELETE ${members}/${member.id}`]: () => Response.json({ ...team, members: 5 }),
    });

    await press(/^\d+ people in Service Desk$/);
    await press('Remove Priya Nair');
    const question = within(await screen.findByRole('alertdialog'));
    expect(
      await question.findByText(/will not see its tickets any more\. 3 open tickets/),
    ).toBeInTheDocument();
    expect(api.to(`DELETE ${members}/${member.id}`)).toHaveLength(0);
    await userEvent.click(question.getByRole('button', { name: 'Remove from team' }));

    await waitFor(() => {
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    });
    expect(api.to(`DELETE ${members}/${member.id}`)).toHaveLength(1);
  });

  it('show an agent who is in them, and nothing to change', async () => {
    open('/teams', { [`GET ${members}`]: () => page([member]) }, agent);

    await press(/^\d+ people in Service Desk$/);
    const list = await dialog();

    expect(await list.findByText('Priya Nair')).toBeInTheDocument();
    expect(list.queryByRole('button', { name: 'Remove Priya Nair' })).not.toBeInTheDocument();
    expect(list.queryByRole('button', { name: 'Add to team' })).not.toBeInTheDocument();
  });
});

describe('Categories', () => {
  it('can be switched off while tickets have them', async () => {
    const { api } = open('/admin/categories', {
      [`GET /categories/${category.id}/impact`]: () => Response.json({ ...noImpact, openTickets: 3 }),
      [`PUT /categories/${category.id}`]: () => Response.json({ ...category, isActive: false }),
    });

    await press('Hardware');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox'));
    expect(await editor.findByRole('link', { name: '3 open tickets' })).toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Deactivate category' }));

    await gone();
    expect(api.to(`PUT /categories/${category.id}`).map(({ body }) => body)).toEqual([
      { name: 'Hardware', isActive: false, version: 1 },
    ]);
  });
});

describe('Settings', () => {
  it('warn about the deadlines, and can be saved twice in a row', async () => {
    let version = 6;
    const { api } = open('/admin/settings', {
      'PUT /admin/settings': ({ body }) => {
        const wanted = body as { timeZone: string; version: number };
        if (wanted.version !== version) return conflict();
        version += 1;
        return Response.json({ ...settings, timeZone: wanted.timeZone, version });
      },
    });
    const zone = await screen.findByRole('combobox', { name: 'Time zone' });
    expect(screen.getByRole('button', { name: 'Save settings' })).toBeDisabled();

    await userEvent.selectOptions(zone, 'UTC');
    expect(screen.getByText(/deadlines of 31 open tickets/)).toBeInTheDocument();
    await press('Save settings');
    expect(await screen.findByText('Settings saved')).toBeInTheDocument();

    await userEvent.selectOptions(zone, 'Europe/Paris');
    expect(screen.queryByText('Settings saved')).not.toBeInTheDocument();
    await press('Save settings');

    expect(await screen.findByText('Settings saved')).toBeInTheDocument();
    expect(api.to('PUT /admin/settings').map(({ body }) => body)).toEqual([
      { timeZone: 'UTC', version: 6 },
      { timeZone: 'Europe/Paris', version: 7 },
    ]);
  });
});
