import { useQuery } from '@tanstack/react-query';
import { Tabs } from 'radix-ui';
import { Link, useParams, useSearchParams } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { ApiError } from '@/lib/api';
import { useNow } from '@/lib/use-now';
import { Activity } from '../components/activity';
import { Composer } from '../components/composer';
import { Conversation } from '../components/conversation';
import { Notice } from '../components/notice';
import { RelatedTickets } from '../components/related-tickets';
import { PriorityMark, TicketStatusBadge } from '../components/ticket-badges';
import { SlaCountdown } from '../components/sla-countdown';
import { TicketActions } from '../components/ticket-actions';
import { TicketDetails } from '../components/ticket-details';
import { TicketTargets } from '../components/ticket-targets';
import { ticketQueries } from '../queries/ticket.options';
import type { TicketDetail } from '../schemas/ticket.schemas';
import { mostUrgent, slaKindLabels } from '../sla';

export function TicketPage() {
  const { ticketId = '' } = useParams();
  const { data, error, isFetching, refetch } = useQuery(ticketQueries.detail(ticketId));
  // An identifier that is not one at all is answered with 404 as well.
  const isGone = error instanceof ApiError && error.status === 404;

  return (
    <div className="mx-auto w-full max-w-[100rem] px-4 py-6 sm:px-6">
      {isGone ? (
        <NotFound />
      ) : data ? (
        // A different ticket starts with an empty composer and closed dialogs.
        <Workspace key={data.id} ticket={data} />
      ) : error ? (
        <ErrorState error={error} onRetry={() => void refetch()} isRetrying={isFetching} />
      ) : (
        <WorkspaceSkeleton />
      )}
    </div>
  );
}

function Workspace({ ticket }: { ticket: TicketDetail }) {
  const urgent = mostUrgent(ticket.sla ?? [], useNow());

  return (
    <>
      <title>{`${ticket.number} ${ticket.subject} · NEXUS`}</title>
      <Notice />
      <header className="mb-6 flex flex-wrap items-start justify-between gap-x-8 gap-y-4">
        <div className="min-w-0 space-y-2">
          <p className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted-foreground">
            <span className="font-mono select-all">{ticket.number}</span>
            <TicketStatusBadge status={ticket.status} />
            <PriorityMark priority={ticket.priority} />
            {urgent && (
              <span className="flex items-center gap-1.5">
                <SlaCountdown sla={urgent} withKind />
                {/* The countdown says it as well, to those who cannot see this. */}
                <span aria-hidden>{slaKindLabels[urgent.kind].toLowerCase()}</span>
              </span>
            )}
          </p>
          <h1 className="text-2xl font-semibold break-words">{ticket.subject}</h1>
        </div>
        <TicketActions ticket={ticket} />
      </header>

      <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_20rem]">
        <Discussion ticket={ticket} />
        <aside aria-label="About this ticket" className="divide-y rounded-lg border bg-card">
          {ticket.sla && <TicketTargets targets={ticket.sla} />}
          <TicketDetails ticket={ticket} />
          <RelatedTickets ticket={ticket} />
        </aside>
      </div>
    </>
  );
}

function Discussion({ ticket }: { ticket: TicketDetail }) {
  const [params, setParams] = useSearchParams();
  const tab = params.get('tab') === 'activity' ? 'activity' : 'conversation';

  return (
    <Tabs.Root
      value={tab}
      onValueChange={(value) => {
        setParams(value === 'activity' ? { tab: value } : {}, { replace: true });
      }}
      className="min-w-0"
    >
      <Tabs.List aria-label="Ticket" className="mb-4 flex gap-4 border-b">
        <Tab value="conversation">Conversation</Tab>
        <Tab value="activity">Activity</Tab>
      </Tabs.List>
      {/* Stays mounted while hidden, so that looking at the activity does not discard a half-written reply. */}
      <Tabs.Content
        value="conversation"
        forceMount
        className="space-y-4 outline-none data-[state=inactive]:hidden"
      >
        <Conversation ticket={ticket} />
        {ticket.abilities.reply ? (
          <Composer ticket={ticket} />
        ) : (
          <p className="rounded-lg border border-dashed px-4 py-3 text-sm text-muted-foreground">
            This ticket is closed.
            {ticket.allowedStatuses.includes('Reopened') && ' Reopen it to continue the conversation.'}
          </p>
        )}
      </Tabs.Content>
      <Tabs.Content value="activity" className="outline-none">
        <Activity ticketId={ticket.id} />
      </Tabs.Content>
    </Tabs.Root>
  );
}

function Tab({ value, children }: { value: string; children: string }) {
  return (
    <Tabs.Trigger
      value={value}
      className="-mb-px h-9 border-b-2 border-transparent text-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset data-[state=active]:border-primary data-[state=active]:font-medium data-[state=active]:text-foreground"
    >
      {children}
    </Tabs.Trigger>
  );
}

function NotFound() {
  return (
    <div className="max-w-md py-10">
      <title>Ticket not found · NEXUS</title>
      <h1 className="text-2xl font-semibold">Ticket not found</h1>
      <p className="mt-2 text-muted-foreground">
        It may have been deleted or moved to another department, or you may not have access to it.
      </p>
      <Button asChild size="sm" className="mt-5">
        <Link to="/tickets">Go to your tickets</Link>
      </Button>
    </div>
  );
}

function WorkspaceSkeleton() {
  return (
    <div role="status">
      <span className="sr-only">Loading ticket</span>
      <Skeleton className="h-5 w-64" />
      <Skeleton className="mt-3 h-8 w-2/3" />
      <div className="mt-8 grid gap-6 lg:grid-cols-[minmax(0,1fr)_20rem]">
        <Skeleton className="h-48" />
        <Skeleton className="h-72" />
      </div>
    </div>
  );
}
