import { useInfiniteQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { LockIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Avatar } from '@/components/avatar';
import { ErrorState } from '@/components/error-state';
import { Timestamp } from '@/components/timestamp';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import type { Person } from '@/features/directory/schemas/directory.schemas';
import { ticketQueries } from '../queries/ticket.options';
import type { TicketAttachment, TicketDetail } from '../schemas/ticket.schemas';
import { AttachmentList } from './attachment-list';

/** The request, then what was said about it, oldest first. The server sends the newest page first. */
export function Conversation({ ticket }: { ticket: TicketDetail }) {
  const { data, error, isFetching, isFetchingNextPage, hasNextPage, fetchNextPage, refetch } =
    useInfiniteQuery(ticketQueries.comments(ticket.id));
  const comments = data?.pages.flatMap((page) => page.items).toReversed();
  const hidden = (data?.pages.at(-1)?.totalCount ?? 0) - (comments?.length ?? 0);

  return (
    <ol aria-label="Conversation" className="space-y-4">
      <Message
        author={ticket.requester}
        createdAt={ticket.createdAt}
        body={ticket.description}
        attachments={ticket.attachments.filter((attachment) => attachment.commentId === null)}
        action="asked"
      />
      {comments === undefined && !error && (
        <li>
          <div role="status" className="space-y-2 rounded-lg border p-4">
            <span className="sr-only">Loading messages</span>
            <Skeleton className="h-4 w-40" />
            <Skeleton className="h-4 w-3/4" />
          </div>
        </li>
      )}
      {error && (
        <li>
          <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
        </li>
      )}
      {hasNextPage && (
        <li className="text-center">
          <Button
            variant="outline"
            size="sm"
            disabled={isFetchingNextPage}
            onClick={() => void fetchNextPage()}
          >
            {isFetchingNextPage
              ? 'Loading…'
              : `Show ${hidden} earlier ${hidden === 1 ? 'message' : 'messages'}`}
          </Button>
        </li>
      )}
      {comments?.map((comment) => (
        <Message
          key={comment.id}
          author={comment.author}
          createdAt={comment.createdAt}
          body={comment.body}
          attachments={ticket.attachments.filter((attachment) => attachment.commentId === comment.id)}
          action={comment.isInternal ? 'wrote an internal note' : 'replied'}
          isInternal={comment.isInternal}
        />
      ))}
    </ol>
  );
}

interface MessageProps {
  author: Person;
  createdAt: string;
  body: string;
  attachments: readonly TicketAttachment[];
  action: string;
  isInternal?: boolean;
}

/** A note differs from a reply in colour, outline, icon and wording, so it cannot be taken for one. */
function Message({ author, createdAt, body, attachments, action, isInternal = false }: MessageProps) {
  return (
    <li>
      <article
        aria-label={`${author.displayName} ${action}`}
        className={cn(
          'rounded-lg border',
          isInternal ? 'border-dashed border-tone-warning-solid/60 bg-tone-warning-surface/60' : 'bg-card',
        )}
      >
        <header className="flex flex-wrap items-center gap-x-2 gap-y-1 px-4 pt-3 text-sm">
          <Avatar name={author.displayName} />
          <span className="font-medium">{author.displayName}</span>
          <span className="text-muted-foreground">
            {isInternal ? 'wrote' : action} <Timestamp value={createdAt} />
          </span>
          {isInternal && <InternalLabel className="ml-auto">Internal note</InternalLabel>}
        </header>
        <div className="space-y-3 px-4 pt-2 pb-4">
          <p className="max-w-[75ch] break-words whitespace-pre-wrap">{body}</p>
          <AttachmentList attachments={attachments} />
        </div>
      </article>
    </li>
  );
}

export function InternalLabel({ children, className }: { children: ReactNode; className?: string }) {
  return (
    <span className={cn('inline-flex items-center gap-1.5 text-xs font-medium text-tone-warning', className)}>
      <LockIcon aria-hidden className="size-3.5" />
      {children}
    </span>
  );
}
