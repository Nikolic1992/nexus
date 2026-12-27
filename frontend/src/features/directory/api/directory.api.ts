import { z } from '@/lib/zod';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import { pageOf } from '@/features/tickets/schemas/ticket.schemas';
import { apiRequest } from '@/lib/api';
import {
  customerSchema,
  departmentItemsSchema,
  departmentsSchema,
  personSchema,
  requesterSchema,
} from '../schemas/directory.schemas';

export interface AssigneeScope {
  departmentId?: string;
  teamId?: string;
}

export interface CustomerListQuery extends ManagedListQuery {
  search?: string;
}

export function fetchDepartments(signal: AbortSignal) {
  return apiRequest('/departments', { schema: departmentsSchema, signal });
}

export function fetchTeams(signal: AbortSignal) {
  return apiRequest('/teams', { schema: departmentItemsSchema, signal });
}

export function fetchCategories(signal: AbortSignal) {
  return apiRequest('/categories', { schema: departmentItemsSchema, signal });
}

export function fetchTags(signal: AbortSignal) {
  return apiRequest('/tags', { schema: z.array(z.string()), signal });
}

export function fetchAssignees({ departmentId, teamId }: AssigneeScope, signal: AbortSignal) {
  return apiRequest('/assignees', {
    schema: z.array(personSchema),
    query: { departmentId, teamId },
    signal,
  });
}

export function fetchRequesters(search: string, signal: AbortSignal) {
  return apiRequest('/requesters', { schema: z.array(requesterSchema), query: { search }, signal });
}

export function fetchCustomers(query: CustomerListQuery, signal: AbortSignal) {
  return apiRequest('/customers', { schema: pageOf(customerSchema), query: { ...query }, signal });
}
