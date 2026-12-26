import { mutationOptions, type QueryClient } from '@tanstack/react-query';
import { directoryKeys } from '@/features/directory/queries/directory.keys';
import { shouldRetry } from '@/lib/api';
import {
  type AssignTicketBody,
  type CommentBody,
  type CreateTicketBody,
  deleteRelated,
  deleteTicket,
  fetchAttachment,
  patchTicket,
  postAssignment,
  postAttachment,
  postComment,
  postRelated,
  postStatus,
  postTicket,
  putWatch,
  type UpdateTicketBody,
} from '../api/tickets.api';
import { ticketKeys } from '../queries/ticket.keys';
import { ticketQueries } from '../queries/ticket.options';
import type { TicketAttachment, TicketDetail, TicketStatus } from '../schemas/ticket.schemas';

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
      const url = URL.createObjectURL(await fetchAttachment(id));
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      link.click();
      // Released later, because some browsers start reading only after the click has been handled.
      setTimeout(() => {
        URL.revokeObjectURL(url);
      }, 60_000);
    },
  });
}
