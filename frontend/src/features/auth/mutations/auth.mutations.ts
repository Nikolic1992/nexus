import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import {
  patchProfile,
  postChangePassword,
  postLogin,
  postLogout,
  postLogoutEverywhere,
  postRegister,
} from '../api/auth.api';
import type { RegisterInput, Session, SignInInput } from '../schemas/auth.schemas';
import { acceptSession, announceSignOut, endSession, setCurrentUser } from '../session';
import { exclusively } from '../session-refresh';

export function signInOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (input: SignInInput) => exclusively(() => postLogin(input)),
    onSuccess: (session: Session) => {
      acceptSession(queryClient, session);
    },
  });
}

export function registerOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (input: RegisterInput) => exclusively(() => postRegister(input)),
    onSuccess: (session: Session) => {
      acceptSession(queryClient, session);
    },
  });
}

export function signOutOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: () => exclusively(postLogout),
    onSuccess: () => {
      endSession(queryClient, { expired: false });
      announceSignOut();
    },
  });
}

export function signOutEverywhereOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: postLogoutEverywhere,
    onSuccess: () => {
      endSession(queryClient, { expired: false });
      announceSignOut();
    },
  });
}

export function changePasswordOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: postChangePassword,
    onSuccess: (session) => {
      acceptSession(queryClient, session);
    },
  });
}

export function updateProfileOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: patchProfile,
    onSuccess: (user) => {
      setCurrentUser(queryClient, user);
    },
  });
}
