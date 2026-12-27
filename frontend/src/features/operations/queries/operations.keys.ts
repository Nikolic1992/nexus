import type { AuditLogQuery } from '../api/operations.api';

export const operationsKeys = {
  all: ['operations'] as const,
  auditLog: (query: AuditLogQuery) => [...operationsKeys.all, 'audit-log', query] as const,
  failedWork: () => [...operationsKeys.all, 'failed-work'] as const,
  failedWorkPage: (page: number, pageSize: number) =>
    [...operationsKeys.failedWork(), { page, pageSize }] as const,
};
