import { z } from '@/lib/zod';
import { personSchema } from '@/features/directory/schemas/directory.schemas';
import { apiDownload, apiRequest } from '@/lib/api';
import type { TicketCriteria, TicketListQuery } from '../list-search';
import {
  attachmentSchema,
  bulkResultSchema,
  commentSchema,
  historyEntrySchema,
  pageOf,
  queueSchema,
  savedViewSchema,
  ticketDetailSchema,
  ticketListItemSchema,
  type TicketPriority,
  type TicketStatus,
} from '../schemas/ticket.schemas';

const noContent = z.undefined();

export interface CreateTicketBody {
  subject: string;
  description: string;
  departmentId: string;
  priority: TicketPriority;
  categoryId?: string;
  requesterId?: string;
  teamId?: string;
  assigneeId?: string;
  dueAt?: string;
  tags?: string[];
}

/** Fields that are left out stay as they are; null clears one. */
export interface UpdateTicketBody {
  version: number;
  subject?: string;
  description?: string;
  priority?: TicketPriority;
  categoryId?: string | null;
  dueAt?: string | null;
  tags?: string[];
}

export interface AssignTicketBody {
  version: number;
  departmentId: string;
  teamId: string | null;
  assigneeId: string | null;
}

/** Either tickets, each with the version that was on the screen, or everything that matches the filters. */
export type BulkTarget = { tickets: readonly { id: string; version: number }[] } | { filter: TicketCriteria };

export type BulkChange =
  { status: TicketStatus } | { priority: TicketPriority } | { placement: Omit<AssignTicketBody, 'version'> };

export type ExportRequest = { sort: string } & ({ ids: readonly string[] } | { filter: TicketCriteria });

export interface SavedViewBody {
  name: string;
  filter: TicketCriteria;
  sort: string;
}

export interface CommentBody {
  body: string;
  isInternal: boolean;
  /** Colleagues whom an internal note addresses. */
  mentions?: string[];
}

export function fetchTickets(query: Partial<TicketListQuery>, signal: AbortSignal) {
  return apiRequest('/tickets', { schema: pageOf(ticketListItemSchema), query, signal });
}

export function fetchQueues(signal: AbortSignal) {
  return apiRequest('/queues', { schema: z.array(queueSchema), signal });
}

export function fetchTicket(id: string, signal: AbortSignal) {
  return apiRequest(`/tickets/${id}`, { schema: ticketDetailSchema, signal });
}

export function fetchComments(id: string, page: number, signal: AbortSignal) {
  return apiRequest(`/tickets/${id}/comments`, { schema: pageOf(commentSchema), query: { page }, signal });
}

export function fetchHistory(id: string, page: number, signal: AbortSignal) {
  return apiRequest(`/tickets/${id}/history`, {
    schema: pageOf(historyEntrySchema),
    query: { page },
    signal,
  });
}

export function postTicket(body: CreateTicketBody, idempotencyKey: string) {
  return apiRequest('/tickets', { method: 'POST', schema: ticketDetailSchema, body, idempotencyKey });
}

export function patchTicket(id: string, body: UpdateTicketBody) {
  return apiRequest(`/tickets/${id}`, { method: 'PATCH', schema: ticketDetailSchema, body });
}

/** Resolves with undefined when the ticket went to a department whose tickets this user cannot see. */
export function postAssignment(id: string, body: AssignTicketBody) {
  return apiRequest(`/tickets/${id}/assign`, { method: 'POST', schema: ticketDetailSchema.optional(), body });
}

export function postStatus(id: string, body: { version: number; status: TicketStatus }) {
  return apiRequest(`/tickets/${id}/status`, { method: 'POST', schema: ticketDetailSchema, body });
}

/** The key is required: a repeated request completes the first one instead of starting another. */
export function postBulk(body: BulkTarget & BulkChange, idempotencyKey: string) {
  return apiRequest('/tickets/bulk', { method: 'POST', schema: bulkResultSchema, body, idempotencyKey });
}

export function fetchExport({ sort, ...request }: ExportRequest) {
  return 'ids' in request
    ? apiDownload('/tickets/export', { method: 'POST', body: { ids: request.ids, sort } })
    : apiDownload('/tickets/export', { query: { ...request.filter, sort } });
}

export function fetchSavedViews(signal: AbortSignal) {
  return apiRequest('/saved-views', { schema: z.array(savedViewSchema), signal });
}

export function postSavedView(body: SavedViewBody) {
  return apiRequest('/saved-views', { method: 'POST', schema: savedViewSchema, body });
}

export function putSavedView(id: string, body: SavedViewBody) {
  return apiRequest(`/saved-views/${id}`, { method: 'PUT', schema: savedViewSchema, body });
}

export function deleteSavedView(id: string) {
  return apiRequest(`/saved-views/${id}`, { method: 'DELETE', schema: noContent });
}

export function deleteTicket(id: string, version: number) {
  return apiRequest(`/tickets/${id}`, { method: 'DELETE', schema: noContent, query: { version } });
}

/** Who can be mentioned in an internal note of this ticket. */
export function fetchColleagues(id: string, search: string, signal: AbortSignal) {
  return apiRequest(`/tickets/${id}/colleagues`, {
    schema: z.array(personSchema),
    query: { search: search || undefined },
    signal,
  });
}

export function postComment(id: string, body: CommentBody, idempotencyKey: string) {
  return apiRequest(`/tickets/${id}/comments`, {
    method: 'POST',
    schema: commentSchema,
    body,
    idempotencyKey,
  });
}

/** With a comment, the file belongs to that message and is seen by the same people. */
export function postAttachment(id: string, file: File, commentId?: string) {
  const body = new FormData();
  body.append('file', file);
  if (commentId !== undefined) body.append('commentId', commentId);
  return apiRequest(`/tickets/${id}/attachments`, { method: 'POST', schema: attachmentSchema, body });
}

export function fetchAttachment(attachmentId: string) {
  return apiDownload(`/attachments/${attachmentId}`);
}

export function putWatch(id: string, watching: boolean) {
  return apiRequest(`/tickets/${id}/watch`, { method: watching ? 'PUT' : 'DELETE', schema: noContent });
}

export function postRelated(id: string, number: string) {
  return apiRequest(`/tickets/${id}/related`, {
    method: 'POST',
    schema: ticketDetailSchema,
    body: { number },
  });
}

export function deleteRelated(id: string, relatedId: string) {
  return apiRequest(`/tickets/${id}/related/${relatedId}`, { method: 'DELETE', schema: ticketDetailSchema });
}
