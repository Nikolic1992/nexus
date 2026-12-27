import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import {
  type DepartmentListQuery,
  fetchCategory,
  fetchCategoryImpact,
  fetchCategoryList,
  fetchDepartment,
  fetchDepartmentImpact,
  fetchDepartmentList,
  fetchMemberImpact,
  fetchRoles,
  fetchSettings,
  fetchTeam,
  fetchTeamImpact,
  fetchTeamList,
  fetchTeamMembers,
  fetchUser,
  fetchUserImpact,
  fetchUsers,
  type InDepartmentListQuery,
  type UserListQuery,
} from '../api/administration.api';
import { administrationKeys } from './administration.keys';

/** A warning has to show what is true now, so its numbers are never taken from a cache. */
const fresh = { staleTime: 0, gcTime: 0 };

export const administrationQueries = {
  users: (query: UserListQuery) =>
    queryOptions({
      queryKey: administrationKeys.list('users', query),
      queryFn: ({ signal }) => fetchUsers(query, signal),
      placeholderData: keepPreviousData,
    }),
  user: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.item('users', id),
      queryFn: ({ signal }) => fetchUser(id, signal),
    }),
  userImpact: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.impact('users', id),
      queryFn: ({ signal }) => fetchUserImpact(id, signal),
      ...fresh,
    }),
  roles: () =>
    queryOptions({
      queryKey: administrationKeys.roles(),
      queryFn: ({ signal }) => fetchRoles(signal),
    }),
  departments: (query: DepartmentListQuery) =>
    queryOptions({
      queryKey: administrationKeys.list('departments', query),
      queryFn: ({ signal }) => fetchDepartmentList(query, signal),
      placeholderData: keepPreviousData,
    }),
  department: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.item('departments', id),
      queryFn: ({ signal }) => fetchDepartment(id, signal),
    }),
  departmentImpact: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.impact('departments', id),
      queryFn: ({ signal }) => fetchDepartmentImpact(id, signal),
      ...fresh,
    }),
  teams: (query: InDepartmentListQuery) =>
    queryOptions({
      queryKey: administrationKeys.list('teams', query),
      queryFn: ({ signal }) => fetchTeamList(query, signal),
      placeholderData: keepPreviousData,
    }),
  team: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.item('teams', id),
      queryFn: ({ signal }) => fetchTeam(id, signal),
    }),
  teamImpact: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.impact('teams', id),
      queryFn: ({ signal }) => fetchTeamImpact(id, signal),
      ...fresh,
    }),
  teamMembers: (teamId: string, query: ManagedListQuery) =>
    queryOptions({
      queryKey: administrationKeys.members(teamId, query),
      queryFn: ({ signal }) => fetchTeamMembers(teamId, query, signal),
      placeholderData: keepPreviousData,
    }),
  memberImpact: (teamId: string, userId: string) =>
    queryOptions({
      queryKey: administrationKeys.memberImpact(teamId, userId),
      queryFn: ({ signal }) => fetchMemberImpact(teamId, userId, signal),
      ...fresh,
    }),
  categories: (query: InDepartmentListQuery) =>
    queryOptions({
      queryKey: administrationKeys.list('categories', query),
      queryFn: ({ signal }) => fetchCategoryList(query, signal),
      placeholderData: keepPreviousData,
    }),
  category: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.item('categories', id),
      queryFn: ({ signal }) => fetchCategory(id, signal),
    }),
  categoryImpact: (id: string) =>
    queryOptions({
      queryKey: administrationKeys.impact('categories', id),
      queryFn: ({ signal }) => fetchCategoryImpact(id, signal),
      ...fresh,
    }),
  settings: () =>
    queryOptions({
      queryKey: administrationKeys.settings(),
      queryFn: ({ signal }) => fetchSettings(signal),
    }),
};
