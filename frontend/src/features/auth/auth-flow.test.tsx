import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import {
  problem,
  renderApp,
  sessionResponse,
  signedIn,
  signedOut,
  stubFetch,
  testUser,
} from '@/test/render-app';

const pending = () => new Promise<Response>(() => undefined);
const urls = (stub: ReturnType<typeof stubFetch>) => stub.mock.calls.map(([url]) => url);

async function fillIn(label: string, text: string) {
  const input = await screen.findByLabelText(label);
  await userEvent.clear(input);
  await userEvent.type(input, text);
}

describe('Protected pages', () => {
  it('send a signed-out visitor to sign in, before any page asks for data, and back afterwards', async () => {
    const fetchStub = stubFetch(
      signedOut((url) => (url === '/api/v1/auth/login' ? sessionResponse() : pending())),
    );
    const { router } = renderApp('/account?tab=x');

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(urls(fetchStub)).toEqual(['/api/v1/auth/refresh']);

    await fillIn('Email', ' ana@nexus.example ');
    await fillIn('Password', 'correct horse battery');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('heading', { name: 'Your account' })).toBeInTheDocument();
    expect(router.state.location.pathname + router.state.location.search).toBe('/account?tab=x');
    expect(JSON.parse(fetchStub.mock.calls[1]?.[1].body as string)).toEqual({
      email: 'ana@nexus.example',
      password: 'correct horse battery',
    });
  });

  it('restore the session on a page load', async () => {
    stubFetch(signedIn(pending));

    renderApp('/account');

    expect(await screen.findByRole('button', { name: 'Account: Ana Marković' })).toBeInTheDocument();
    expect(localStorage).toHaveLength(1); // The sidebar preference; never a token.
  });

  it('explain an outage at start-up instead of claiming the user is signed out', async () => {
    stubFetch(() => {
      throw new TypeError('Failed to fetch');
    });

    renderApp('/account');

    expect(await screen.findByRole('heading', { name: 'NEXUS could not be reached' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reload' })).toBeInTheDocument();
  });

  it('return to the sign-in page when the session ends while working', async () => {
    let signedInYet = false;
    stubFetch((url) => {
      if (url === '/api/v1/auth/refresh' && !signedInYet) {
        signedInYet = true;
        return sessionResponse();
      }
      return problem(401, 'auth.session_ended', 'Your session has ended');
    });
    const { router, queryClient } = renderApp('/system/status');

    expect(await screen.findByText(/Your session has ended/)).toBeInTheDocument();
    expect(router.state.location.search).toBe('?next=%2Fsystem%2Fstatus');
    expect(
      queryClient
        .getQueryCache()
        .getAll()
        .map((query) => query.queryKey[0]),
    ).toEqual(['auth']);
  });
});

describe('Sign-in page', () => {
  it('sends a signed-in user onwards', async () => {
    stubFetch(signedIn(pending));

    const { router } = renderApp('/sign-in?next=/account');

    expect(await screen.findByRole('heading', { name: 'Your account' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/account');
  });

  it('checks the fields before sending anything and moves focus to the first problem', async () => {
    const fetchStub = stubFetch(signedOut(pending));
    renderApp('/sign-in');

    await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }));

    const email = screen.getByLabelText('Email');
    expect(email).toHaveAccessibleDescription('Enter your email address.');
    expect(screen.getByLabelText('Password')).toHaveAccessibleDescription('Enter your password.');
    await waitFor(() => {
      expect(email).toHaveFocus();
    });
    expect(urls(fetchStub)).toEqual(['/api/v1/auth/refresh']);
  });

  it('shows a refusal, keeps what was typed and allows another attempt', async () => {
    let correct = false;
    stubFetch(
      signedOut((url) => {
        if (url !== '/api/v1/auth/login') return pending();
        return correct
          ? sessionResponse()
          : problem(401, 'auth.invalid_credentials', 'Email or password is incorrect');
      }),
    );
    renderApp('/sign-in');
    await fillIn('Email', 'ana@nexus.example');
    await fillIn('Password', 'wrong');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Email or password is incorrect');
    expect(screen.getByLabelText('Email')).toHaveValue('ana@nexus.example');

    correct = true;
    await fillIn('Password', 'correct horse battery');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('button', { name: 'Account: Ana Marković' })).toBeInTheDocument();
  });

  it('can reveal the password', async () => {
    stubFetch(signedOut(pending));
    renderApp('/sign-in');

    const input = await screen.findByLabelText('Password');
    expect(input).toHaveAttribute('type', 'password');
    await userEvent.click(screen.getByRole('button', { name: 'Show password' }));

    expect(input).toHaveAttribute('type', 'text');
  });
});

describe('Registration page', () => {
  it('puts a message from the server next to its field, and clears it once the field changes', async () => {
    let taken = true;
    stubFetch(
      signedOut((url) => {
        if (url !== '/api/v1/auth/register') return pending();
        return taken
          ? problem(400, 'validation', 'Invalid', {
              email: ['An account with this email address already exists.'],
            })
          : sessionResponse();
      }),
    );
    renderApp('/register');
    await fillIn('Full name', 'Ana Marković');
    await fillIn('Email', 'taken@nexus.example');
    await fillIn('Password', 'correct horse battery');
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

    const email = screen.getByLabelText('Email');
    await waitFor(() => {
      expect(email).toHaveAccessibleDescription('An account with this email address already exists.');
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    taken = false;
    await fillIn('Email', 'ana@nexus.example');
    expect(email).toHaveAttribute('aria-invalid', 'false');
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

    expect(await screen.findByRole('button', { name: 'Account: Ana Marković' })).toBeInTheDocument();
  });

  it('asks for a long enough password', async () => {
    stubFetch(signedOut(pending));
    renderApp('/register');

    await fillIn('Password', 'short');
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

    expect(screen.getByLabelText('Password')).toHaveAccessibleDescription('Use at least 12 characters.');
  });
});

describe('Signing out', () => {
  async function openMenu() {
    await userEvent.click(await screen.findByRole('button', { name: /^Account:/ }));
  }

  it('leaves for a plain sign-in page and forgets everything that was loaded', async () => {
    stubFetch(
      signedIn((url) => (url === '/api/v1/auth/logout' ? new Response(null, { status: 204 }) : pending())),
    );
    const { router, queryClient } = renderApp('/account');
    queryClient.setQueryData(['tickets', 'list'], ['private']);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }));

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(router.state.location.search).toBe('');
    expect(queryClient.getQueryData(['tickets', 'list'])).toBeUndefined();
    expect(screen.queryByText(/Your session has ended/)).not.toBeInTheDocument();
  });

  it('says so when it did not work', async () => {
    stubFetch(
      signedIn((url) => (url === '/api/v1/auth/logout' ? new Response(null, { status: 502 }) : pending())),
    );
    renderApp('/account');

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('You are still signed in');
  });

  it('in one tab signs out the others', async () => {
    stubFetch(signedIn(pending));
    renderApp('/account');
    await screen.findByRole('heading', { name: 'Your account' });

    const otherTab = new BroadcastChannel('nexus.session');
    otherTab.postMessage('signed-out');

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    otherTab.close();
  });
});

describe('Account page', () => {
  it('shows what the user may do', async () => {
    stubFetch(signedIn(pending));
    renderApp('/account');

    const access = within(await screen.findByRole('region', { name: 'Access' }));
    expect(access.getByText('Requester')).toBeInTheDocument();
    expect(access.getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'View tickets',
      'Create tickets',
    ]);
  });

  it('updates the name everywhere', async () => {
    stubFetch(
      signedIn((_, init) =>
        init.method === 'PATCH' ? Response.json({ ...testUser, displayName: 'Ana M.' }) : pending(),
      ),
    );
    renderApp('/account');

    await fillIn('Full name', 'Ana M.');
    await userEvent.click(screen.getByRole('button', { name: 'Save name' }));

    expect(await screen.findByText('Name saved')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Account: Ana M.' })).toBeInTheDocument();
  });

  it('changes the password, continues with the new session and empties the form', async () => {
    const fetchStub = stubFetch(
      signedIn((url, init) => {
        if (url === '/api/v1/auth/change-password') return sessionResponse(testUser, 'token-2');
        return init.method === 'PATCH' ? Response.json(testUser) : pending();
      }),
    );
    renderApp('/account');

    await fillIn('Current password', 'correct horse battery');
    await fillIn('New password', 'an entirely new phrase');
    await userEvent.click(screen.getByRole('button', { name: 'Change password' }));

    expect(await screen.findByText('Password changed')).toBeInTheDocument();
    expect(screen.getByLabelText('New password')).toHaveValue('');

    await userEvent.click(screen.getByRole('button', { name: 'Save name' }));
    await screen.findByText('Name saved');
    const headers = new Headers(fetchStub.mock.calls.at(-1)?.[1].headers);
    expect(headers.get('Authorization')).toBe('Bearer token-2');
  });
});
