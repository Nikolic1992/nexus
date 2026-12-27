import { useQuery } from '@tanstack/react-query';
import { Avatar } from '@/components/avatar';
import { NumberLink } from '@/features/tickets/components/number-link';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { formatDuration } from '@/lib/format';
import type { Period } from '../period';
import { dashboardQueries } from '../queries/dashboard.options';
import { Panel, PanelBody, PanelEmpty } from './panel';

export function PerformancePanel({ period, className }: { period: Period; className?: string }) {
  return (
    <Panel
      title="Agent performance"
      description="Tickets resolved in the period, credited to whoever owned them at that moment"
      className={className}
    >
      <PanelBody
        query={useQuery(dashboardQueries.performance(period))}
        loadingLabel="Loading agent performance"
      >
        {({ agents, agentCount, departmentIds }) => {
          if (agents.length === 0) {
            return <PanelEmpty>Nobody owned or resolved a ticket in this period.</PanelEmpty>;
          }

          const largest = Math.max(...agents.map(({ resolved }) => resolved), 1);

          return (
            <>
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead className="border-y text-xs text-muted-foreground">
                    <tr>
                      <th scope="col" className="px-4 py-2 text-left font-medium">
                        Agent
                      </th>
                      <th
                        scope="col"
                        className="w-1/3 py-2 pr-2 text-left font-medium @max-xl:w-auto @max-xl:text-right"
                      >
                        Resolved
                      </th>
                      <th scope="col" className="px-2 py-2 text-right font-medium">
                        Average time
                      </th>
                      <th scope="col" className="py-2 pr-4 pl-2 text-right font-medium">
                        Open now
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y tabular-nums">
                    {agents.map(({ agent, resolved, averageResolutionMinutes, open }) => (
                      <tr key={agent.id}>
                        <th
                          scope="row"
                          className="max-w-0 min-w-28 px-4 py-2 text-left font-normal @max-xs:min-w-20 @max-xs:pr-1 @xl:w-1/3"
                        >
                          <span className="flex items-center gap-2">
                            <Avatar name={agent.displayName} className="@max-md:hidden" />
                            <span className="truncate">{agent.displayName}</span>
                          </span>
                        </th>
                        <td className="py-2 pr-2">
                          <span className="flex items-center gap-2 @max-xl:justify-end">
                            <span className="w-7 text-right font-medium">
                              {resolved.toLocaleString('en-GB')}
                            </span>
                            <span aria-hidden className="flex-1 @max-xl:hidden">
                              <span
                                className="block h-2 rounded-r-sm bg-chart-2"
                                style={{ width: `${(resolved / largest) * 100}%` }}
                              />
                            </span>
                          </span>
                        </td>
                        <td className="px-2 py-2 text-right whitespace-nowrap">
                          {averageResolutionMinutes === null ? (
                            <span className="text-muted-foreground">–</span>
                          ) : (
                            formatDuration(averageResolutionMinutes)
                          )}
                        </td>
                        <td className="py-2 pr-4 pl-2 text-right">
                          <NumberLink
                            value={open}
                            label={`open tickets of ${agent.displayName}`}
                            search={{
                              assignee: [agent.id],
                              status: unfinishedStatuses,
                              departmentId: departmentIds,
                            }}
                          />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {agentCount > agents.length && (
                <p className="border-t px-4 py-2 text-xs text-muted-foreground">
                  The {agents.length} of {agentCount} agents who resolved most.
                </p>
              )}
            </>
          );
        }}
      </PanelBody>
    </Panel>
  );
}
