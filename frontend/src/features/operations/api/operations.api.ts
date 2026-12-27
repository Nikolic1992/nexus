import { pageOf } from '@/features/tickets/schemas/ticket.schemas';
import { apiRequest } from '@/lib/api';
import { auditEntrySchema, failedWorkSchema, retryResultSchema } from '../schemas/operations.schemas';

interface PageQuery {
  page: number;
  pageSize: number;
}

export interface AuditLogQuery extends PageQuery {
  entityType: readonly string[];
  entityId: string | undefined;
  /** A person's identifier, or "none" for what NEXUS did by itself. */
  actor: string | undefined;
  from: string | undefined;
  to: string | undefined;
}

export function fetchAuditLog(query: AuditLogQuery, signal: AbortSignal) {
  return apiRequest('/admin/audit-log', { schema: pageOf(auditEntrySchema), query: { ...query }, signal });
}

export function fetchFailedWork(query: PageQuery, signal: AbortSignal) {
  return apiRequest('/admin/failed-work', { schema: pageOf(failedWorkSchema), query: { ...query }, signal });
}

export function postRetry(ids: readonly string[]) {
  return apiRequest('/admin/failed-work/retry', { method: 'POST', schema: retryResultSchema, body: { ids } });
}
