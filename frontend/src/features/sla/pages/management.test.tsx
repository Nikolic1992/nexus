import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { problem, renderApp, testUser } from '@/test/render-app';
import { administrator, officeHours, policy, rule, run } from '@/test/sla-data';
import { agent, page, stubTicketApi } from '@/test/ticket-data';

const policies = '/admin/sla-policies';
const hours = '/admin/business-hours';
const rules = '/admin/workflow-rules';

const lists = {
  'GET /sla/policies': () => page([policy]),
  'GET /sla/business-hours': () => page([officeHours]),
  'GET /sla/business-hours/hours-1': () => Response.json(officeHours),
  'GET /workflow-rules': () => page([rule]),
};
const conflict = () => problem(409, 'concurrency.conflict', 'This has changed');

function open(path: string, routes: Parameters<typeof stubTicketApi>[0] = {}) {
  const api = stubTicketApi({ ...lists, ...routes }, administrator);
  return { api, ...renderApp(path) };
}

const press = async (name: string | RegExp) => userEvent.click(await screen.findByRole('button', { name }));
const dialog = async () => within(await screen.findByRole('dialog'));
const gone = () =>
  waitFor(() => {
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

describe('Management of the SLA', () => {
  it('is in the navigation of those who may manage it', async () => {
    open(policies);

    await screen.findByRole('row', { name: /IT service/ });
    const navigation = within(screen.getByRole('navigation', { name: 'Main' }));
    expect(navigation.getByRole('link', { current: 'page' })).toHaveTextContent('SLA policies');
    expect(navigation.getByRole('link', { name: 'Business hours' })).toHaveAttribute('href', hours);
    expect(navigation.getByRole('link', { name: 'Workflow rules' })).toHaveAttribute('href', rules);
  });

  it.each([agent, testUser])('is closed to everybody else, also by address', async (user) => {
    const api = stubTicketApi(lists, user);

    for (const path of [policies, hours, rules]) {
      const { router } = renderApp(path);
      expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument();
      expect(screen.queryByRole('link', { name: 'SLA policies' })).not.toBeInTheDocument();
      router.dispose();
      document.body.replaceChildren();
    }
    expect(api.calls.filter(({ path }) => path.startsWith('/sla') || path.startsWith('/workflow'))).toEqual(
      [],
    );
  });

  it('sorts and turns pages on the server, and keeps both in the address', async () => {
    const { api, router } = open(`${policies}?sort=-updatedAt&page=2`, {
      'GET /sla/policies': () => Response.json({ items: [policy], page: 2, pageSize: 25, totalCount: 60 }),
    });
    await screen.findByText('26–50 of 60');
    expect(api.to('GET /sla/policies')[0]?.query.toString()).toBe('page=2&pageSize=25&sort=-updatedAt');

    await userEvent.click(
      within(screen.getByRole('columnheader', { name: 'Policy' })).getByRole('button', { name: 'Policy' }),
    );

    await waitFor(() => {
      expect(router.state.location.search).toBe('');
    });
    await waitFor(() => {
      expect(api.to('GET /sla/policies').at(-1)?.query.toString()).toBe('page=1&pageSize=25&sort=name');
    });
  });

  it('says what to do when there is nothing yet, and explains a failure', async () => {
    let broken = true;
    open(rules, {
      'GET /workflow-rules': () => (broken ? problem(400, 'odd', 'Something odd happened') : page([])),
    });

    expect(await screen.findByRole('alert')).toHaveTextContent('Something odd happened');
    broken = false;
    await press('Try again');
    expect(await screen.findByRole('heading', { name: 'No rule yet' })).toBeInTheDocument();
  });
});

describe('SLA policies', () => {
  it('are created with targets in words', async () => {
    const { api } = open(policies, {
      'POST /sla/policies': () => Response.json(policy, { status: 201 }),
    });

    await press('New policy');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('button', { name: 'Create policy' }));
    for (const text of ['Enter a name.', 'Choose business hours.', 'Enter at least one target.']) {
      expect(await editor.findByText(text)).toBeInTheDocument();
    }
    expect(api.to('POST /sla/policies')).toHaveLength(0);

    await userEvent.type(editor.getByRole('textbox', { name: 'Name' }), ' Everybody ');
    await userEvent.selectOptions(editor.getByRole('combobox', { name: 'Business hours' }), 'Office');
    const response = editor.getByRole('textbox', { name: 'First response, Critical' });
    await userEvent.type(response, '30');
    await userEvent.click(editor.getByRole('button', { name: 'Create policy' }));
    // A number alone could be minutes or hours.
    expect(await editor.findByText('Write it like 30 min, 4 h or 1 h 30 min.')).toBeInTheDocument();
    await userEvent.type(response, ' min');
    await userEvent.type(editor.getByRole('textbox', { name: 'Resolution, Low' }), '1 h 30 min');
    await userEvent.click(editor.getByRole('button', { name: 'Create policy' }));

    await gone();
    const none = { firstResponseMinutes: null, resolutionMinutes: null };
    expect(api.to('POST /sla/policies').map(({ body }) => body)).toEqual([
      {
        name: 'Everybody',
        departmentId: null,
        businessHoursId: 'hours-1',
        warningPercent: 80,
        targets: [
          { priority: 'Critical', firstResponseMinutes: 30, resolutionMinutes: null },
          { priority: 'High', ...none },
          { priority: 'Medium', ...none },
          { priority: 'Low', firstResponseMinutes: null, resolutionMinutes: 90 },
        ],
        escalations: [],
      },
    ]);
  });

  it('escalate only to teams of their own department', async () => {
    const { api } = open(policies, { 'PUT /sla/policies/policy-1': () => Response.json(policy) });

    await press('IT service');
    const editor = await dialog();
    const escalation = within(editor.getByRole('group', { name: 'Escalation 1' }));
    const team = escalation.getByRole('combobox', { name: 'Hand to team' });
    await within(team).findByRole('option', { name: 'Service Desk' });
    expect(within(team).queryByRole('option', { name: 'Payables' })).not.toBeInTheDocument();

    await userEvent.selectOptions(editor.getByRole('combobox', { name: 'Department' }), 'Finance');
    expect(team).toHaveValue('');
    await userEvent.selectOptions(escalation.getByRole('combobox', { name: 'Raise priority to' }), '');
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));
    expect(await editor.findByText(/Choose what each escalation does/)).toBeInTheDocument();

    await userEvent.selectOptions(team, 'Payables');
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));
    await gone();
    expect(api.to('PUT /sla/policies/policy-1')[0]?.body).toMatchObject({
      version: 7,
      departmentId: 'dep-fin',
      escalations: [{ kind: 'Resolution', trigger: 'Breached', teamId: 'team-pay', priority: null }],
    });
  });

  it('show what the server objects to beside the field', async () => {
    open(policies, {
      'PUT /sla/policies/policy-1': () =>
        problem(400, 'validation.failed', 'Some values are not valid', {
          departmentId: ['This department already has a policy.'],
        }),
    });

    await press('IT service');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Save changes' }));

    expect(await screen.findByText('This department already has a policy.')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Department' })).toBeInvalid();
  });

  it('give the focus back to where the editor was opened', async () => {
    open(policies);

    await press('IT service');
    await dialog();
    await userEvent.keyboard('{Escape}');

    await gone();
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'IT service' })).toHaveFocus();
    });
  });

  it('that somebody else changed are replaced only on purpose', async () => {
    const theirs = { ...policy, name: 'IT, reworked', version: 8 };
    const { api } = open(policies, {
      'GET /sla/policies/policy-1': () => Response.json(theirs),
      'PUT /sla/policies/policy-1': ({ body }) =>
        (body as { version: number }).version === 8 ? Response.json(theirs) : conflict(),
    });

    await press('IT service');
    const editor = await dialog();
    const name = editor.getByRole('textbox', { name: 'Name' });
    await userEvent.clear(name);
    await userEvent.type(name, 'Mine');
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    expect(await editor.findByRole('alert')).toHaveTextContent('Nothing of yours has been saved yet');
    expect(name).toHaveValue('Mine');
    await userEvent.click(editor.getByRole('button', { name: 'Replace their version' }));
    await gone();
    expect(api.to('PUT /sla/policies/policy-1').map(({ body }) => body)).toMatchObject([
      { name: 'Mine', version: 7 },
      { name: 'Mine', version: 8 },
    ]);
  });

  it('can be looked at as somebody else left them', async () => {
    const theirs = { ...policy, name: 'IT, reworked', warningPercent: 60, version: 8 };
    open(policies, {
      'GET /sla/policies/policy-1': () => Response.json(theirs),
      'PUT /sla/policies/policy-1': conflict,
    });

    await press('IT service');
    const editor = await dialog();
    await userEvent.type(editor.getByRole('textbox', { name: 'Name' }), ' 2');
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));
    await userEvent.click(await editor.findByRole('button', { name: 'Show their version instead' }));

    expect(editor.getByRole('textbox', { name: 'Name' })).toHaveValue('IT, reworked');
    expect(editor.getByRole('textbox', { name: /^Warn when/ })).toHaveValue('60');
    expect(editor.getByRole('button', { name: 'Save changes' })).toBeInTheDocument();
  });

  it('are deleted after a question', async () => {
    const { api } = open(policies, {
      'DELETE /sla/policies/policy-1': () => new Response(null, { status: 204 }),
    });

    await press('IT service');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Delete…' }));
    const question = within(await screen.findByRole('alertdialog'));
    expect(question.getByText(/Missed deadlines stay on record/)).toBeInTheDocument();
    await userEvent.click(question.getByRole('button', { name: 'Delete policy' }));

    await gone();
    expect(api.to('DELETE /sla/policies/policy-1')[0]?.query.toString()).toBe('version=7');
  });
});

describe('Business hours', () => {
  it('are described in a line, and edited day by day', async () => {
    const { api } = open(hours, {
      'PUT /sla/business-hours/hours-1': () => Response.json(officeHours),
    });
    const row = await screen.findByRole('row', { name: /Office/ });
    expect(row).toHaveTextContent('Mon–Fri 08:00–17:00');

    await press('Office');
    const editor = await dialog();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Monday' }));
    // A new day begins like the one before it.
    await userEvent.click(editor.getByRole('checkbox', { name: 'Saturday' }));
    fireEvent.change(editor.getByLabelText('Saturday, from'), { target: { value: '22:00' } });
    expect(editor.getByText('next day')).toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Add another period on Friday' }));
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));
    expect(await editor.findByText('Enter when each period begins and ends.')).toBeInTheDocument();
    await userEvent.click(editor.getByRole('button', { name: 'Remove Friday, period 2' }));
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    await gone();
    const [tuesday, wednesday, thursday, friday] = officeHours.periods.slice(1);
    expect(api.to('PUT /sla/business-hours/hours-1')[0]?.body).toEqual({
      name: 'Office',
      version: 3,
      periods: [
        tuesday,
        wednesday,
        thursday,
        friday,
        { day: 'Saturday', opensAt: '22:00:00', closesAt: '17:00:00' },
      ],
    });
  });

  it('that a policy uses are not deleted', async () => {
    open(hours, {
      'DELETE /sla/business-hours/hours-1': () =>
        problem(422, 'business_hours.in_use', 'A policy uses these business hours'),
    });

    await press('Office');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Delete…' }));
    const question = within(await screen.findByRole('alertdialog'));
    await userEvent.click(question.getByRole('button', { name: 'Delete hours' }));

    expect(await question.findByRole('alert')).toHaveTextContent('A policy uses these business hours');
  });

  it('have holidays, each saved on top of the version before', async () => {
    let current = officeHours;
    const { api } = open(hours, {
      'GET /sla/business-hours/hours-1': () => Response.json(current),
      'POST /sla/business-hours/hours-1/holidays': ({ body }) => {
        const { date, name } = body as { date: string; name: string };
        current = {
          ...current,
          version: 4,
          holidays: [...current.holidays, { id: 'holiday-2', date, name }],
        };
        return Response.json(current);
      },
      'DELETE /sla/business-hours/hours-1/holidays/holiday-1': () => {
        current = { ...current, version: 5, holidays: current.holidays.slice(1) };
        return Response.json(current);
      },
    });

    await press('Holidays of Office, 1');
    const editor = await dialog();
    fireEvent.change(editor.getByLabelText('Day'), { target: { value: '2027-02-15' } });
    await userEvent.type(editor.getByRole('textbox', { name: 'Name' }), 'Statehood Day{Enter}');
    expect(await editor.findByRole('row', { name: /Statehood Day/ })).toHaveTextContent('Mon, 15 Feb 2027');
    expect(editor.getByRole('textbox', { name: 'Name' })).toHaveValue('');

    const remove = editor.getByRole('button', { name: 'Remove New Year, Fri, 1 Jan 2027' });
    await waitFor(() => {
      expect(remove).toBeEnabled();
    });
    await userEvent.click(remove);
    await waitFor(() => {
      expect(editor.queryByRole('row', { name: /New Year/ })).not.toBeInTheDocument();
    });
    expect(api.to('POST /sla/business-hours/hours-1/holidays')[0]?.body).toEqual({
      date: '2027-02-15',
      name: 'Statehood Day',
      version: 3,
    });
    expect(api.to('DELETE /sla/business-hours/hours-1/holidays/holiday-1')[0]?.query.toString()).toBe(
      'version=4',
    );
  });
});

describe('Workflow rules', () => {
  it('say what they do, whether they can, and what they did', async () => {
    open(rules, {
      'GET /workflow-rules': () =>
        page([{ ...rule, problem: 'The team “Service Desk” is deactivated.', isActive: false }]),
      'GET /workflow-rules/rule-1/executions': () =>
        page([
          run,
          { ...run, id: 'run-2', ticket: null, outcome: 'Failed', detail: 'The team was deactivated.' },
        ]),
    });
    const row = await screen.findByRole('row', { name: /Critical IT/ });
    expect(row).toHaveTextContent('Critical · IT Support');
    expect(row).toHaveTextContent('Hand to Service Desk');
    expect(row).toHaveTextContent('The team “Service Desk” is deactivated.');
    expect(row).toHaveTextContent('Off');

    await press('Runs of Critical IT');
    const runs = await dialog();
    expect(await runs.findByRole('link', { name: 'Laptop does not start' })).toHaveAttribute(
      'href',
      '/tickets/ticket-1',
    );
    expect(runs.getByRole('row', { name: /A ticket you cannot see/ })).toHaveTextContent(
      'The team was deactivated.',
    );
  });

  it('need a condition and an action, and offer only what fits together', async () => {
    const { api } = open(rules, {
      'POST /workflow-rules': () => Response.json(rule, { status: 201 }),
    });

    await press('New rule');
    const editor = await dialog();
    await userEvent.type(editor.getByRole('textbox', { name: 'Name' }), 'Critical IT');
    await userEvent.click(editor.getByRole('button', { name: 'Create rule' }));
    expect(await editor.findByText('Choose at least one condition.')).toBeInTheDocument();
    expect(editor.getByText('Choose at least one action.')).toBeInTheDocument();

    expect(editor.getByRole('combobox', { name: 'Hand to team' })).toBeDisabled();
    await userEvent.click(editor.getByRole('checkbox', { name: 'Critical' }));
    await userEvent.selectOptions(editor.getByRole('combobox', { name: 'Department' }), 'IT Support');
    await userEvent.selectOptions(editor.getByRole('combobox', { name: 'Hand to team' }), 'Service Desk');
    const assignee = editor.getByRole('combobox', { name: 'Assign to' });
    await within(assignee).findByRole('option', { name: 'Priya Nair' });
    await userEvent.selectOptions(assignee, 'Priya Nair');
    expect(api.to('GET /assignees').at(-1)?.query.toString()).toBe('departmentId=dep-it&teamId=team-desk');
    await userEvent.click(editor.getByRole('button', { name: 'Create rule' }));

    await gone();
    expect(api.to('POST /workflow-rules').map(({ body }) => body)).toEqual([
      {
        name: 'Critical IT',
        isActive: true,
        position: 100,
        departmentId: 'dep-it',
        categoryId: null,
        priorities: ['Critical'],
        teamId: 'team-desk',
        assigneeId: 'agent-2',
        setPriority: null,
      },
    ]);
  });

  it('keep a deactivated team visible, and can be switched off without choosing another', async () => {
    const { api } = open(rules, {
      'GET /workflow-rules': () => page([{ ...rule, team: { id: 'team-old', name: 'Night Shift' } }]),
      'PUT /workflow-rules/rule-1': () => Response.json(rule),
    });

    await press('Critical IT');
    const editor = await dialog();
    const team = editor.getByRole('combobox', { name: 'Hand to team' });
    expect(team).toHaveValue('team-old');
    expect(within(team).getByRole('option', { selected: true })).toHaveTextContent(/^Night Shift/);
    await userEvent.click(editor.getByRole('checkbox', { name: 'Switched on' }));
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }));

    await gone();
    expect(api.to('PUT /workflow-rules/rule-1')[0]?.body).toMatchObject({
      isActive: false,
      teamId: 'team-old',
      version: 2,
    });
  });
});
