import { z } from 'zod';
import { apiDownload, apiRequest } from '@/lib/api';
import type { TicketListQuery } from '../list-search';
import {
  attachmentSchema,
  commentSchema,
  historyEntrySchema,
  pageOf,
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

export interface CommentBody {
  body: string;
  isInternal: boolean;
}

export function fetchTickets(query: TicketListQuery, signal: AbortSignal) {
  return apiRequest('/tickets', { schema: pageOf(ticketListItemSchema), query, signal });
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

export function deleteTicket(id: string, version: number) {
  return apiRequest(`/tickets/${id}`, { method: 'DELETE', schema: noContent, query: { version } });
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
