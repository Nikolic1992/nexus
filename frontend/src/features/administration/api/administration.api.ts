import { z } from '@/lib/zod';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import { pageOf } from '@/features/tickets/schemas/ticket.schemas';
import { apiRequest } from '@/lib/api';
import {
  categoryImpactSchema,
  departmentImpactSchema,
  managedCategorySchema,
  managedDepartmentSchema,
  managedTeamSchema,
  memberImpactSchema,
  type RoleName,
  roleSchema,
  settingsSchema,
  teamImpactSchema,
  teamMemberSchema,
  userImpactSchema,
  userSchema,
} from '../schemas/administration.schemas';

export interface UserListQuery extends ManagedListQuery {
  search?: string;
  role?: readonly string[];
  isActive?: string;
}

export interface DepartmentListQuery extends ManagedListQuery {
  isActive?: string;
}

/** For teams and categories. */
export interface InDepartmentListQuery extends DepartmentListQuery {
  departmentId?: string;
}

/** Every change names the version it is based on. */
type Versioned<TBody> = TBody & { version: number };

export interface UserBody {
  role: RoleName;
  isActive: boolean;
}

export interface RoleBody {
  permissions: string[];
}

export interface DepartmentBody {
  key: string;
  name: string;
  description: string | null;
  isActive: boolean;
}

/** For a team or a category. */
export interface InDepartmentBody {
  departmentId: string;
  name: string;
  isActive: boolean;
}

export interface SettingsBody {
  timeZone: string;
}

export function fetchUsers(query: UserListQuery, signal: AbortSignal) {
  return apiRequest('/users', { schema: pageOf(userSchema), query: { ...query }, signal });
}

export function fetchUser(id: string, signal: AbortSignal) {
  return apiRequest(`/users/${id}`, { schema: userSchema, signal });
}

export function fetchUserImpact(id: string, signal: AbortSignal) {
  return apiRequest(`/users/${id}/impact`, { schema: userImpactSchema, signal });
}

export function putUser(id: string, body: Versioned<UserBody>) {
  return apiRequest(`/users/${id}`, { method: 'PUT', schema: userSchema, body });
}

export function fetchRoles(signal: AbortSignal) {
  return apiRequest('/roles', { schema: z.array(roleSchema), signal });
}

export function putRole(name: string, body: Versioned<RoleBody>) {
  return apiRequest(`/roles/${name}`, { method: 'PUT', schema: roleSchema, body });
}

export function fetchDepartmentList(query: DepartmentListQuery, signal: AbortSignal) {
  return apiRequest('/departments/overview', {
    schema: pageOf(managedDepartmentSchema),
    query: { ...query },
    signal,
  });
}

export function fetchDepartment(id: string, signal: AbortSignal) {
  return apiRequest(`/departments/${id}`, { schema: managedDepartmentSchema, signal });
}

export function fetchDepartmentImpact(id: string, signal: AbortSignal) {
  return apiRequest(`/departments/${id}/impact`, { schema: departmentImpactSchema, signal });
}

export function postDepartment({ key, name, description }: DepartmentBody) {
  return apiRequest('/departments', {
    method: 'POST',
    schema: managedDepartmentSchema,
    body: { key, name, description },
  });
}

export function putDepartment(
  id: string,
  { name, description, isActive, version }: Versioned<DepartmentBody>,
) {
  return apiRequest(`/departments/${id}`, {
    method: 'PUT',
    schema: managedDepartmentSchema,
    body: { name, description, isActive, version },
  });
}

export function fetchTeamList(query: InDepartmentListQuery, signal: AbortSignal) {
  return apiRequest('/teams/overview', { schema: pageOf(managedTeamSchema), query: { ...query }, signal });
}

export function fetchTeam(id: string, signal: AbortSignal) {
  return apiRequest(`/teams/${id}`, { schema: managedTeamSchema, signal });
}

export function fetchTeamImpact(id: string, signal: AbortSignal) {
  return apiRequest(`/teams/${id}/impact`, { schema: teamImpactSchema, signal });
}

export function postTeam({ departmentId, name }: InDepartmentBody) {
  return apiRequest('/teams', { method: 'POST', schema: managedTeamSchema, body: { departmentId, name } });
}

export function putTeam(id: string, { name, isActive, version }: Versioned<InDepartmentBody>) {
  return apiRequest(`/teams/${id}`, {
    method: 'PUT',
    schema: managedTeamSchema,
    body: { name, isActive, version },
  });
}

export function fetchTeamMembers(teamId: string, query: ManagedListQuery, signal: AbortSignal) {
  return apiRequest(`/teams/${teamId}/members`, {
    schema: pageOf(teamMemberSchema),
    query: { ...query },
    signal,
  });
}

export function fetchMemberImpact(teamId: string, userId: string, signal: AbortSignal) {
  return apiRequest(`/teams/${teamId}/members/${userId}/impact`, { schema: memberImpactSchema, signal });
}

export function putTeamMember(teamId: string, userId: string) {
  return apiRequest(`/teams/${teamId}/members/${userId}`, { method: 'PUT', schema: managedTeamSchema });
}

export function deleteTeamMember(teamId: string, userId: string) {
  return apiRequest(`/teams/${teamId}/members/${userId}`, { method: 'DELETE', schema: managedTeamSchema });
}

export function fetchCategoryList(query: InDepartmentListQuery, signal: AbortSignal) {
  return apiRequest('/categories/overview', {
    schema: pageOf(managedCategorySchema),
    query: { ...query },
    signal,
  });
}

export function fetchCategory(id: string, signal: AbortSignal) {
  return apiRequest(`/categories/${id}`, { schema: managedCategorySchema, signal });
}

export function fetchCategoryImpact(id: string, signal: AbortSignal) {
  return apiRequest(`/categories/${id}/impact`, { schema: categoryImpactSchema, signal });
}

export function postCategory({ departmentId, name }: InDepartmentBody) {
  return apiRequest('/categories', {
    method: 'POST',
    schema: managedCategorySchema,
    body: { departmentId, name },
  });
}

export function putCategory(id: string, { name, isActive, version }: Versioned<InDepartmentBody>) {
  return apiRequest(`/categories/${id}`, {
    method: 'PUT',
    schema: managedCategorySchema,
    body: { name, isActive, version },
  });
}

export function fetchSettings(signal: AbortSignal) {
  return apiRequest('/admin/settings', { schema: settingsSchema, signal });
}

export function putSettings(body: Versioned<SettingsBody>) {
  return apiRequest('/admin/settings', { method: 'PUT', schema: settingsSchema, body });
}
