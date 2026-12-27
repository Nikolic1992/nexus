import { z } from 'zod';
import { pageOf, type TicketPriority } from '@/features/tickets/schemas/ticket.schemas';
import { apiRequest } from '@/lib/api';
import {
  businessHoursSchema,
  ruleRunSchema,
  type SlaPolicy,
  slaPolicySchema,
  workflowRuleSchema,
  type WorkingPeriod,
} from '../schemas/sla.schemas';

const noContent = z.undefined();

export interface ManagedListQuery {
  page: number;
  pageSize: number;
  sort: string;
}

/** Every change names the version it is based on. */
interface Versioned {
  version: number;
}

export interface PolicyBody {
  name: string;
  departmentId: string | null;
  businessHoursId: string;
  warningPercent: number;
  targets: SlaPolicy['targets'];
  escalations: (Pick<SlaPolicy['escalations'][number], 'kind' | 'trigger' | 'priority'> & {
    teamId: string | null;
  })[];
}

export interface BusinessHoursBody {
  name: string;
  periods: WorkingPeriod[];
}

export interface HolidayBody {
  date: string;
  name: string;
}

export interface RuleBody {
  name: string;
  isActive: boolean;
  position: number;
  departmentId: string | null;
  categoryId: string | null;
  priorities: TicketPriority[];
  teamId: string | null;
  assigneeId: string | null;
  setPriority: TicketPriority | null;
}

export function fetchPolicies(query: ManagedListQuery, signal: AbortSignal) {
  return apiRequest('/sla/policies', { schema: pageOf(slaPolicySchema), query: { ...query }, signal });
}

export function fetchPolicy(id: string, signal: AbortSignal) {
  return apiRequest(`/sla/policies/${id}`, { schema: slaPolicySchema, signal });
}

export function postPolicy(body: PolicyBody) {
  return apiRequest('/sla/policies', { method: 'POST', schema: slaPolicySchema, body });
}

export function putPolicy(id: string, body: PolicyBody & Versioned) {
  return apiRequest(`/sla/policies/${id}`, { method: 'PUT', schema: slaPolicySchema, body });
}

export function deletePolicy(id: string, version: number) {
  return apiRequest(`/sla/policies/${id}`, { method: 'DELETE', schema: noContent, query: { version } });
}

export function fetchBusinessHoursList(query: ManagedListQuery, signal: AbortSignal) {
  return apiRequest('/sla/business-hours', {
    schema: pageOf(businessHoursSchema),
    query: { ...query },
    signal,
  });
}

export function fetchBusinessHours(id: string, signal: AbortSignal) {
  return apiRequest(`/sla/business-hours/${id}`, { schema: businessHoursSchema, signal });
}

export function postBusinessHours(body: BusinessHoursBody) {
  return apiRequest('/sla/business-hours', { method: 'POST', schema: businessHoursSchema, body });
}

export function putBusinessHours(id: string, body: BusinessHoursBody & Versioned) {
  return apiRequest(`/sla/business-hours/${id}`, { method: 'PUT', schema: businessHoursSchema, body });
}

export function deleteBusinessHours(id: string, version: number) {
  return apiRequest(`/sla/business-hours/${id}`, { method: 'DELETE', schema: noContent, query: { version } });
}

export function postHoliday(id: string, body: HolidayBody & Versioned) {
  return apiRequest(`/sla/business-hours/${id}/holidays`, {
    method: 'POST',
    schema: businessHoursSchema,
    body,
  });
}

export function deleteHoliday(id: string, holidayId: string, version: number) {
  return apiRequest(`/sla/business-hours/${id}/holidays/${holidayId}`, {
    method: 'DELETE',
    schema: businessHoursSchema,
    query: { version },
  });
}

export function fetchRules(query: ManagedListQuery, signal: AbortSignal) {
  return apiRequest('/workflow-rules', {
    schema: pageOf(workflowRuleSchema),
    query: { ...query },
    signal,
  });
}

export function fetchRule(id: string, signal: AbortSignal) {
  return apiRequest(`/workflow-rules/${id}`, { schema: workflowRuleSchema, signal });
}

export function fetchRuleRuns(id: string, page: number, pageSize: number, signal: AbortSignal) {
  return apiRequest(`/workflow-rules/${id}/executions`, {
    schema: pageOf(ruleRunSchema),
    query: { page, pageSize },
    signal,
  });
}

export function postRule(body: RuleBody) {
  return apiRequest('/workflow-rules', { method: 'POST', schema: workflowRuleSchema, body });
}

export function putRule(id: string, body: RuleBody & Versioned) {
  return apiRequest(`/workflow-rules/${id}`, { method: 'PUT', schema: workflowRuleSchema, body });
}

export function deleteRule(id: string, version: number) {
  return apiRequest(`/workflow-rules/${id}`, { method: 'DELETE', schema: noContent, query: { version } });
}
