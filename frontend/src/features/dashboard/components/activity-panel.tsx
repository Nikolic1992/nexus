import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { Avatar } from '@/components/avatar';
import { Timestamp } from '@/components/timestamp';
import { summaryOf } from '@/features/tickets/activity-text';
import { dashboardQueries } from '../queries/dashboard.options';
import { Panel, PanelBody, PanelEmpty } from './panel';

export function ActivityPanel({ className }: { className?: string }) {
  return (
    <Panel title="Recent activity" description="Latest changes to tickets you can see" className={className}>
      <PanelBody query={useQuery(dashboardQueries.activity())} loadingLabel="Loading recent activity">
        {(entries) =>
          entries.length === 0 ? (
            <PanelEmpty>Nothing has happened yet.</PanelEmpty>
          ) : (
            <ol className="divide-y border-t">
              {entries.map((entry) => (
                <li key={entry.id} className="flex gap-3 px-4 py-2 text-sm">
                  <Avatar name={entry.actor.displayName} className="mt-0.5" />
                  <div className="min-w-0 flex-1">
                    <p className="break-words">
                      <span className="font-medium">{entry.actor.displayName}</span> {summaryOf(entry)}
                    </p>
                    <p className="flex gap-2 text-xs text-muted-foreground">
                      <Link
                        to={`/tickets/${entry.ticket.id}`}
                        title={entry.ticket.subject}
                        className="min-w-0 truncate rounded-sm underline-offset-4 outline-none hover:text-foreground hover:underline focus-visible:ring-2 focus-visible:ring-ring"
                      >
                        {entry.ticket.subject}
                      </Link>
                      <Timestamp value={entry.occurredAt} className="ml-auto shrink-0" />
                    </p>
                  </div>
                </li>
              ))}
            </ol>
          )
        }
      </PanelBody>
    </Panel>
  );
}
