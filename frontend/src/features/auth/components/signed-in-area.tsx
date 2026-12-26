import { useQuery } from '@tanstack/react-query';
import { Fragment, type ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router';
import { CurrentUserContext } from '../current-user';
import { sessionOptions } from '../queries/auth.options';
import { SIGN_IN_PATH, signInPathFrom } from '../return-path';

/** Provides the current user, and leaves for the sign-in page as soon as the session ends. */
export function SignedInArea({ children }: { children: ReactNode }) {
  const { data: session } = useQuery(sessionOptions());
  const location = useLocation();

  if (!session?.user) {
    return <Navigate to={session?.expired ? signInPathFrom(location) : SIGN_IN_PATH} replace />;
  }

  return (
    <CurrentUserContext value={session.user}>
      {/* A different user gets a new tree, so no component keeps state or data of the previous one. */}
      <Fragment key={session.user.id}>{children}</Fragment>
    </CurrentUserContext>
  );
}
