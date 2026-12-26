import type { QueryClient } from '@tanstack/react-query';
import { connectAuthentication, setAccessToken } from '@/lib/api';
import { authKeys } from './queries/auth.keys';
import { sessionOptions } from './queries/auth.options';
import type { CurrentUser, Session } from './schemas/auth.schemas';
import { refreshSession } from './session-refresh';

const CHANNEL_NAME = 'nexus.session';

let channel: BroadcastChannel | undefined;

/** Connects the API client and other tabs to this query client. Called once at start-up. */
export function connectSession(queryClient: QueryClient): void {
  connectAuthentication({
    renew: async () => {
      const session = await refreshSession();
      if (session) acceptSession(queryClient, session);
      return session?.accessToken ?? null;
    },
    onSessionEnded: () => {
      endSession(queryClient, { expired: true });
    },
  });

  channel?.close();
  channel = new BroadcastChannel(CHANNEL_NAME);
  channel.onmessage = () => {
    endSession(queryClient, { expired: false });
  };
}

export function acceptSession(queryClient: QueryClient, session: Session): void {
  const previous = queryClient.getQueryData(sessionOptions().queryKey)?.user;

  // Another tab may have signed in as somebody else. Nothing cached for the old user may be shown.
  if (previous?.id !== session.user.id) forgetServerData(queryClient);

  setAccessToken(session.accessToken);
  setCurrentUser(queryClient, session.user);
}

export function setCurrentUser(queryClient: QueryClient, user: CurrentUser): void {
  queryClient.setQueryData(sessionOptions().queryKey, { user, expired: false });
}

export function endSession(queryClient: QueryClient, { expired }: { expired: boolean }): void {
  setAccessToken(null);
  forgetServerData(queryClient);
  queryClient.setQueryData(sessionOptions().queryKey, { user: null, expired });
}

export function announceSignOut(): void {
  channel?.postMessage('signed-out');
}

function forgetServerData(queryClient: QueryClient): void {
  queryClient.removeQueries({ predicate: ({ queryKey }) => queryKey[0] !== authKeys.all[0] });
}
