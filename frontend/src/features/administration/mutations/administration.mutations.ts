import { mutationOptions, type Query, type QueryClient } from '@tanstack/react-query';
import type { Save } from '@/components/managed/use-versioned-save';
import { authKeys } from '@/features/auth/queries/auth.keys';
import {
  deleteTeamMember,
  type DepartmentBody,
  type InDepartmentBody,
  postCategory,
  postDepartment,
  postTeam,
  putCategory,
  putDepartment,
  putRole,
  putSettings,
  putTeam,
  putTeamMember,
  putUser,
  type RoleBody,
  type SettingsBody,
  type UserBody,
} from '../api/administration.api';
import { administrationKeys } from '../queries/administration.keys';

/**
 * Who works where decides about names, numbers, rules and tickets on every other page. All of it is loaded
 * again when it is next looked at. Only who is signed in stays, because nobody can change that for themselves.
 */
async function refresh(queryClient: QueryClient) {
  // A warning on the screen is about what has just been done. It has nothing left to count.
  const isWarning = ({ queryKey }: Query) => queryKey.includes('impact');

  void queryClient.invalidateQueries({
    predicate: (query) => query.queryKey[0] !== authKeys.all[0] && !isWarning(query),
  });
  // The list behind the dialog is up to date when the dialog closes.
  await queryClient.invalidateQueries(
    { queryKey: administrationKeys.all, predicate: (query) => !isWarning(query) },
    { cancelRefetch: false },
  );
}

/** These records exist as long as the installation does, or are made elsewhere. They are only ever changed. */
function versionOf({ base }: Save<unknown>): { id: string; version: number } {
  if (!base) throw new Error('There is nothing to change.');
  return base;
}

export function saveUserOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (save: Save<UserBody>) => {
      const { id, version } = versionOf(save);
      return putUser(id, { ...save.body, version });
    },
    onSuccess: () => refresh(queryClient),
  });
}

export function saveRoleOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (save: Save<RoleBody>) => {
      const { id, version } = versionOf(save);
      return putRole(id, { ...save.body, version });
    },
    onSuccess: () => refresh(queryClient),
  });
}

export function saveDepartmentOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<DepartmentBody>) =>
      base ? putDepartment(base.id, { ...body, version: base.version }) : postDepartment(body),
    onSuccess: () => refresh(queryClient),
  });
}

export function saveTeamOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<InDepartmentBody>) =>
      base ? putTeam(base.id, { ...body, version: base.version }) : postTeam(body),
    onSuccess: () => refresh(queryClient),
  });
}

export function addTeamMemberOptions(queryClient: QueryClient, teamId: string) {
  return mutationOptions({
    mutationFn: (userId: string) => putTeamMember(teamId, userId),
    onSuccess: () => refresh(queryClient),
  });
}

export function removeTeamMemberOptions(queryClient: QueryClient, teamId: string) {
  return mutationOptions({
    mutationFn: (userId: string) => deleteTeamMember(teamId, userId),
    onSuccess: () => refresh(queryClient),
  });
}

export function saveCategoryOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ base, body }: Save<InDepartmentBody>) =>
      base ? putCategory(base.id, { ...body, version: base.version }) : postCategory(body),
    onSuccess: () => refresh(queryClient),
  });
}

export function saveSettingsOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (save: Save<SettingsBody>) => putSettings({ ...save.body, version: versionOf(save).version }),
    onSuccess: (settings) => {
      queryClient.setQueryData(administrationKeys.settings(), settings);
      return refresh(queryClient);
    },
  });
}
