import type { QueryClient } from '@tanstack/react-query';
import { type MiddlewareFunction, redirect } from 'react-router';
import { sessionOptions } from './queries/auth.options';
import { readReturnPath, signInPathFrom } from './return-path';

// These decide what to show. They protect nothing by themselves: the API authorises every request.

/** Runs before any loader below it, so no page asks for data until the session is known. */
export function requireUser(queryClient: QueryClient): MiddlewareFunction {
  return async ({ request }) => {
    const { user } = await queryClient.query(sessionOptions());
    if (!user) throw redirect(signInPathFrom(new URL(request.url)));
  };
}

/** Sends people who are already signed in past the sign-in and registration pages. */
export function requireGuest(queryClient: QueryClient): MiddlewareFunction {
  return async ({ request }) => {
    const { user } = await queryClient.query(sessionOptions());
    if (user) throw redirect(readReturnPath(new URL(request.url).search));
  };
}
