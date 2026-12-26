import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { renderApp, signedIn, stubFetch } from '@/test/render-app';

describe('Application shell', () => {
  beforeEach(() => {
    stubFetch(signedIn(() => new Promise<Response>(() => undefined)));
  });

  it('marks the current page in the navigation', async () => {
    renderApp('/system/status');

    expect(await screen.findByRole('link', { name: 'System status' })).toHaveAttribute(
      'aria-current',
      'page',
    );
  });

  it('collapses with the keyboard and keeps every destination named', async () => {
    renderApp('/system/status');
    const toggle = await screen.findByRole('button', { name: 'Collapse sidebar' });

    await userEvent.keyboard('{Control>}b{/Control}');

    expect(toggle).toHaveAttribute('aria-pressed', 'true');
    expect(localStorage.getItem('nexus.sidebar-collapsed')).toBe('true');
    expect(screen.getByRole('link', { name: 'System status' })).toBeInTheDocument();
  });

  it('switches theme and remembers the choice', async () => {
    renderApp('/system/status');

    await userEvent.click(await screen.findByRole('button', { name: /^Theme/ }));
    await userEvent.click(await screen.findByRole('menuitemradio', { name: 'Dark' }));

    expect(document.documentElement).toHaveClass('dark');
    expect(localStorage.getItem('nexus.theme')).toBe('dark');
  });

  it('offers a way back from an unknown address', async () => {
    renderApp('/no-such-page');

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Go to the start page' })).toHaveAttribute('href', '/');
  });
});
