import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { type AuditLogQuery, fetchAuditLog, fetchFailedWork } from '../api/operations.api';
import { operationsKeys } from './operations.keys';

/** Both change without anybody touching the page. */
const SOON_STALE = 5_000;

export const operationsQueries = {
  auditLog: (query: AuditLogQuery) =>
    queryOptions({
      queryKey: operationsKeys.auditLog(query),
      queryFn: ({ signal }) => fetchAuditLog(query, signal),
      placeholderData: keepPreviousData,
      staleTime: SOON_STALE,
    }),
  failedWork: (page: number, pageSize: number) =>
    queryOptions({
      queryKey: operationsKeys.failedWorkPage(page, pageSize),
      queryFn: ({ signal }) => fetchFailedWork({ page, pageSize }, signal),
      placeholderData: keepPreviousData,
      staleTime: SOON_STALE,
    }),
};
