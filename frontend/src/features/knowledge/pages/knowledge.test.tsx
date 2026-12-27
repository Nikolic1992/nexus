import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { CurrentUser } from '@/features/auth/schemas/auth.schemas';
import { article, draft } from '@/test/article-data';
import { problem, renderApp, testUser } from '@/test/render-app';
import { agent, page, stubTicketApi } from '@/test/ticket-data';

type Routes = Parameters<typeof stubTicketApi>[0];

const path = `/articles/${article.id}`;
const defaults: Routes = {
  'GET /articles': () => page([article, draft]),
  'GET /articles/abilities': () => Response.json({ write: true, writeForEverybody: false }),
  [`GET ${path}`]: () => Response.json(article),
};

function open(address: string, routes: Routes = {}, who: CurrentUser = agent) {
  const api = stubTicketApi({ ...defaults, ...routes }, who);
  return { api, ...renderApp(address) };
}

const press = async (name: string) => userEvent.click(await screen.findByRole('button', { name }));

describe('The list of articles', () => {
  it('asks the server for the best matches of a search, and for another order only when somebody wants one', async () => {
    const { api, router } = open('/knowledge?sort=title');
    await screen.findByRole('link', { name: article.title });

    await userEvent.type(screen.getByRole('searchbox', { name: 'Search articles' }), 'vpn');
    await waitFor(() => {
      expect(router.state.location.search).toBe('?search=vpn');
    });
    const last = () => api.to('GET /articles').at(-1)?.query.toString();
    await waitFor(() => {
      expect(last()).toContain('search=vpn');
    });
    expect(last()).not.toContain('title');

    await press('Title');
    await waitFor(() => {
      expect(last()).toMatch(/sort=title.*search=vpn/);
    });
    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'State' }), 'Drafts');
    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Department' }), 'Whole organisation');
    await waitFor(() => {
      expect(last()).toMatch(/departmentId=none.*state=Draft/);
    });
  });

  it('offers writing only to those who can', async () => {
    open('/knowledge');
    expect(await screen.findByRole('link', { name: 'New article' })).toHaveAttribute(
      'href',
      '/knowledge/new',
    );
  });

  it('shows a reader neither states nor buttons, and does not ask what they may write', async () => {
    const { api } = open('/knowledge?state=Draft', { 'GET /articles': () => page([article]) }, testUser);
    await screen.findByRole('link', { name: article.title });

    const navigation = within(screen.getByRole('navigation', { name: 'Main' }));
    expect(navigation.getByRole('link', { current: 'page' })).toHaveTextContent('Knowledge base');
    expect(screen.queryByRole('link', { name: 'New article' })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'State' })).not.toBeInTheDocument();
    expect(api.to('GET /articles/abilities')).toHaveLength(0);
    expect(api.to('GET /articles')[0]?.query.has('state')).toBe(false);
  });
});

describe('An article', () => {
  it('is shown with its formatting, and with a way to ask', async () => {
    open(
      `/knowledge/${article.id}`,
      { [`GET ${path}`]: () => Response.json({ ...article, mayChange: false }) },
      testUser,
    );

    expect(await screen.findByRole('heading', { level: 1, name: article.title })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: 'Connect' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open a ticket' })).toHaveAttribute('href', '/tickets/new');
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
  });

  it('that does not exist and one that is hidden look the same', async () => {
    open(`/knowledge/${article.id}`, { [`GET ${path}`]: () => problem(404, 'not_found', 'Not found') });
    expect(await screen.findByRole('heading', { name: 'Article not found' })).toBeInTheDocument();
  });
});

describe('Writing an article', () => {
  it('starts as a draft for the only department of the writer', async () => {
    const { api, router } = open('/knowledge/new', {
      'POST /articles': () => Response.json(draft, { status: 201 }),
      [`GET /articles/${draft.id}`]: () => Response.json(draft),
    });

    await userEvent.type(await screen.findByRole('textbox', { name: 'Title' }), ' Install software ');
    const from = screen.getByRole('combobox', { name: 'From' });
    expect(within(from).getAllByRole('option')).toHaveLength(1);
    expect(from).toHaveValue('dep-it');
    await userEvent.type(
      screen.getByRole('textbox', { name: 'Text' }),
      'Open the **portal** or [[ask](/tickets/new).',
    );
    expect(await within(screen.getByRole('region', { name: 'Preview' })).findByText('portal')).toBeVisible();
    // What was written would be lost with this page.
    expect(screen.getByRole('link', { name: /^ask/ })).toHaveAttribute('target', '_blank');
    await press('Save draft');

    expect(await screen.findByText(/^The draft was saved/)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(`/knowledge/${draft.id}`);
    expect(api.to('POST /articles').map(({ body }) => body)).toEqual([
      {
        title: 'Install software',
        body: 'Open the **portal** or [ask](/tickets/new).',
        departmentId: 'dep-it',
        categoryId: null,
        state: 'Draft',
      },
    ]);
  });

  it('checks the fields first, and lets administrators write for everybody', async () => {
    const { api } = open('/knowledge/new', {
      'GET /articles/abilities': () => Response.json({ write: true, writeForEverybody: true }),
      'POST /articles': () =>
        problem(400, 'validation', 'Invalid', { title: ['This title is not allowed.'] }),
    });

    await press('Save draft');
    expect(screen.getByRole('textbox', { name: 'Title' })).toHaveAccessibleDescription(/Enter a title/);
    expect(screen.getByRole('combobox', { name: 'From' })).toHaveAccessibleDescription(
      'Choose who it is from.',
    );
    expect(api.to('POST /articles')).toHaveLength(0);

    await userEvent.type(screen.getByRole('textbox', { name: 'Title' }), 'Rules');
    await userEvent.type(screen.getByRole('textbox', { name: 'Text' }), 'Be kind.');
    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'From' }), 'Whole organisation');
    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'State' }), 'Published');
    await press('Publish');

    await waitFor(() => {
      expect(screen.getByRole('textbox', { name: 'Title' })).toHaveAccessibleDescription(
        /This title is not allowed/,
      );
    });
    expect(api.to('POST /articles')[0]?.body).toMatchObject({ departmentId: null, state: 'Published' });
  });

  it('replaces the version of somebody else only on purpose', async () => {
    const theirs = { ...article, title: 'Theirs', version: 4 };
    let isChanged = false;
    const { api } = open(`/knowledge/${article.id}/edit`, {
      [`GET ${path}`]: () => Response.json(isChanged ? theirs : article),
      [`PUT ${path}`]: ({ body }) => {
        isChanged = true;
        return (body as { version: number }).version === 4
          ? Response.json({ ...theirs, title: 'Mine', version: 5 })
          : problem(409, 'concurrency.conflict', 'This has changed');
      },
    });
    const title = await screen.findByRole('textbox', { name: 'Title' });
    await userEvent.clear(title);
    await userEvent.type(title, 'Mine');

    await press('Save changes');
    expect(await screen.findByRole('alert')).toHaveTextContent('Someone else saved changes');
    expect(title).toHaveValue('Mine');
    await press('Replace their version');

    expect(await screen.findByText('Your changes are published.')).toBeInTheDocument();
    expect(api.to(`PUT ${path}`).map(({ body }) => (body as { version: number }).version)).toEqual([3, 4]);
  });

  it('keeps a department and a category that are no longer offered', async () => {
    const old = {
      ...article,
      department: { id: 'dep-old', name: 'Mainframes' },
      category: { id: 'cat-old', name: 'Punch cards' },
    };
    const { api } = open(`/knowledge/${article.id}/edit`, {
      [`GET ${path}`]: () => Response.json(old),
      [`PUT ${path}`]: () => Response.json({ ...old, version: 4 }),
    });

    expect(
      await screen.findByRole('option', { name: 'Punch cards (no longer available)' }),
    ).toBeInTheDocument();
    await press('Save changes');

    await screen.findByText('Your changes are published.');
    expect(api.to(`PUT ${path}`)[0]?.body).toMatchObject({ departmentId: 'dep-old', categoryId: 'cat-old' });
  });

  it('ends with a deletion only after a question', async () => {
    const { api } = open(`/knowledge/${article.id}/edit`, {
      [`DELETE ${path}`]: () => new Response(null, { status: 204 }),
    });

    await press('Delete…');
    await userEvent.click(await screen.findByRole('button', { name: 'Cancel' }));
    // Not at the top of the page, where the keyboard would have to start again.
    expect(screen.getByRole('button', { name: 'Delete…' })).toHaveFocus();

    await press('Delete…');
    const question = within(await screen.findByRole('alertdialog'));
    expect(api.to(`DELETE ${path}`)).toHaveLength(0);
    await userEvent.click(question.getByRole('button', { name: 'Delete article' }));

    expect(await screen.findByText(`“${article.title}” was deleted.`)).toBeInTheDocument();
    expect(api.to(`DELETE ${path}`)[0]?.query.get('version')).toBe('3');
  });

  it('is explained to those who cannot', async () => {
    open('/knowledge/new', {}, testUser);
    expect(await screen.findByText(/^Your role does not include this page/)).toBeInTheDocument();
  });

  it.each([
    ['/knowledge/new', /^You write articles for the departments that you work in/],
    [`/knowledge/${article.id}/edit`, /This one belongs to others/],
  ])('is explained to staff without the department at %s', async (address, text) => {
    open(address, {
      'GET /articles/abilities': () => Response.json({ write: false, writeForEverybody: false }),
      [`GET ${path}`]: () => Response.json({ ...article, mayChange: false }),
    });
    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Title' })).not.toBeInTheDocument();
  });
});
