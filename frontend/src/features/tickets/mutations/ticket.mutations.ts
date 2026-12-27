import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import { directoryKeys } from '@/features/directory/queries/directory.keys';
import { shouldRetry } from '@/lib/api';
import { saveFile } from '@/lib/save-file';
import {
  type AssignTicketBody,
  type BulkChange,
  type BulkTarget,
  type CommentBody,
  type CreateTicketBody,
  deleteRelated,
  deleteSavedView,
  deleteTicket,
  type ExportRequest,
  fetchAttachment,
  fetchExport,
  patchTicket,
  postAssignment,
  postAttachment,
  postBulk,
  postComment,
  postRelated,
  postSavedView,
  postStatus,
  postTicket,
  putSavedView,
  putWatch,
  type SavedViewBody,
  type UpdateTicketBody,
} from '../api/tickets.api';
import { ticketKeys } from '../queries/ticket.keys';
import { ticketQueries } from '../queries/ticket.options';
import type { SavedView, TicketAttachment, TicketDetail, TicketStatus } from '../schemas/ticket.schemas';

export interface FailedFile {
  file: File;
  error: unknown;
}

/** Shows the answer of a command at once, and lets everything derived from the ticket load again. */
async function acceptTicket(queryClient: QueryClient, ticket: TicketDetail) {
  const { queryKey } = ticketQueries.detail(ticket.id);
  await queryClient.cancelQueries({ queryKey });
  queryClient.setQueryData(queryKey, ticket);
  void queryClient.invalidateQueries({ queryKey: ticketKeys.history(ticket.id) });
  void queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
}

/**
 * Uploads one after the other. A file that is refused does not undo the message it came with, so
 * failures are returned instead of thrown.
 */
async function uploadAll(ticketId: string, files: readonly File[], commentId?: string) {
  const failed: FailedFile[] = [];

  for (const file of files) {
    try {
      await postAttachment(ticketId, file, commentId);
    } catch (error) {
      failed.push({ file, error });
    }
  }

  return failed;
}

export function createTicketOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: async ({
      body,
      key,
      files,
    }: {
      body: CreateTicketBody;
      key: string;
      files: readonly File[];
    }) => {
      const ticket = await postTicket(body, key);
      return { ticket, failedFiles: await uploadAll(ticket.id, files) };
    },
    // Safe, because the key makes a repeated request return the first ticket.
    retry: shouldRetry,
    onSuccess: ({ ticket }) => {
      void queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
      void queryClient.invalidateQueries({ queryKey: ticketKeys.detail(ticket.id) });
      void queryClient.invalidateQueries({ queryKey: directoryKeys.tags() });
    },
  });
}

export function updateTicketOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: (body: UpdateTicketBody) => patchTicket(ticketId, body),
    onSuccess: (ticket) => {
      void queryClient.invalidateQueries({ queryKey: directoryKeys.tags() });
      return acceptTicket(queryClient, ticket);
    },
  });
}

/** After a conflict the screen has to catch up before anybody can decide again. */
function refreshTicket(queryClient: QueryClient, ticketId: string) {
  return queryClient.invalidateQueries({ queryKey: ticketKeys.detail(ticketId) });
}

export function assignTicketOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: (body: AssignTicketBody) => postAssignment(ticketId, body),
    onSuccess: async (ticket) => {
      if (ticket) {
        await acceptTicket(queryClient, ticket);
      } else {
        void queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
      }
    },
    onError: () => refreshTicket(queryClient, ticketId),
  });
}

export function changeStatusOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: (body: { version: number; status: TicketStatus }) => postStatus(ticketId, body),
    onSuccess: (ticket) => acceptTicket(queryClient, ticket),
    onError: () => refreshTicket(queryClient, ticketId),
  });
}

export function deleteTicketOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: (version: number) => deleteTicket(ticketId, version),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ticketKeys.lists() }),
    onError: () => refreshTicket(queryClient, ticketId),
  });
}

export function sendMessageOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: async ({ body, key, files }: { body: CommentBody; key: string; files: readonly File[] }) => {
      const comment = await postComment(ticketId, body, key);
      return { comment, failedFiles: await uploadAll(ticketId, files, comment.id) };
    },
    retry: shouldRetry,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
      return refreshTicket(queryClient, ticketId);
    },
  });
}

/** Undone when it fails: nothing else depends on it, and waiting for the server would feel slow. */
export function watchTicketOptions(queryClient: QueryClient, ticketId: string) {
  const { queryKey } = ticketQueries.detail(ticketId);
  const show = (isWatching: boolean) =>
    queryClient.setQueryData(queryKey, (ticket) => ticket && { ...ticket, isWatching });

  return mutationOptions({
    mutationFn: (watching: boolean) => putWatch(ticketId, watching),
    onMutate: async (watching) => {
      await queryClient.cancelQueries({ queryKey });
      show(watching);
    },
    onError: (_error, watching) => {
      show(!watching);
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ticketKeys.lists() }),
  });
}

export function addRelatedOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: (number: string) => postRelated(ticketId, number),
    onSuccess: (ticket) => acceptTicket(queryClient, ticket),
  });
}

export function removeRelatedOptions(queryClient: QueryClient, ticketId: string) {
  return mutationOptions({
    mutationFn: (relatedId: string) => deleteRelated(ticketId, relatedId),
    onSuccess: (ticket) => acceptTicket(queryClient, ticket),
  });
}

export function downloadAttachmentOptions() {
  return mutationOptions({
    mutationFn: async ({ id, fileName }: TicketAttachment) => {
      const { content } = await fetchAttachment(id);
      saveFile(content, fileName);
    },
  });
}

/** Nothing is saved unless the whole file has arrived. */
export function exportTicketsOptions() {
  return mutationOptions({
    mutationFn: async (request: ExportRequest) => {
      const { content, fileName } = await fetchExport(request);
      saveFile(content, fileName ?? 'nexus-tickets.csv');
    },
  });
}

export function bulkChangeOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: ({ body, key }: { body: BulkTarget & BulkChange; key: string }) => postBulk(body, key),
    // Safe, because the key makes a repeated request complete the first one.
    retry: shouldRetry,
    // Also after a failure: some of the tickets may have changed before it.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: ticketKeys.lists() });
      void queryClient.invalidateQueries({ queryKey: ticketKeys.details() });
    },
  });
}

/** Creates a view, or replaces the one with this id. */
export function saveViewOptions(queryClient: QueryClient) {
  const { queryKey } = ticketQueries.savedViews();

  return mutationOptions({
    mutationFn: ({ id, body }: { id?: string; body: SavedViewBody }) =>
      id === undefined ? postSavedView(body) : putSavedView(id, body),
    onSuccess: async (saved) => {
      await queryClient.cancelQueries({ queryKey });
      queryClient.setQueryData(queryKey, (views: SavedView[] = []) =>
        [...views.filter(({ id }) => id !== saved.id), saved].toSorted((a, b) =>
          a.name.localeCompare(b.name),
        ),
      );
    },
  });
}

export function deleteViewOptions(queryClient: QueryClient) {
  return mutationOptions({
    mutationFn: (id: string) => deleteSavedView(id),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ticketKeys.savedViews() }),
  });
}
