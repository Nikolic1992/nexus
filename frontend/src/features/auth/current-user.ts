import { createContext, use } from 'react';
import type { CurrentUser } from './schemas/auth.schemas';

export const CurrentUserContext = createContext<CurrentUser | null>(null);

/** The signed-in user. Available everywhere inside SignedInArea. */
export function useCurrentUser(): CurrentUser {
  const user = use(CurrentUserContext);
  if (!user) throw new Error('useCurrentUser was called outside SignedInArea.');
  return user;
}
