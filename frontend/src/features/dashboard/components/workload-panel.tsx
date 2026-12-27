import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import type { ListSearch } from '@/features/tickets/list-search';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { dashboardQueries } from '../queries/dashboard.options';
import type { TeamWorkload } from '../schemas/dashboard.schemas';
import { NumberLink } from './number-link';
import { Panel, PanelBody, PanelEmpty } from './panel';

const SHOWN = 10;

const columns: { key: 'unassigned' | 'overdue' | 'urgent'; label: string; search: Partial<ListSearch> }[] = [
  { key: 'unassigned', label: 'Unassigned', search: { status: unfinishedStatuses, assignee: ['none'] } },
  { key: 'overdue', label: 'Overdue', search: { overdue: true } },
  { key: 'urgent', label: 'Urgent', search: { status: unfinishedStatuses, priority: ['Critical', 'High'] } },
];

export function WorkloadPanel({ className }: { className?: string }) {
  const [showsAll, setShowsAll] = useState(false);

  return (
    <Panel title="Team workload" description="Open tickets of each team" className={className}>
      <PanelBody query={useQuery(dashboardQueries.workload())} loadingLabel="Loading team workload">
        {({ teams }) =>
          teams.length === 0 ? (
            <PanelEmpty>
              You do not belong to a team yet. An administrator can add you to one, and its tickets then
              appear here.
            </PanelEmpty>
          ) : (
            <>
              <WorkloadTable teams={showsAll ? teams : teams.slice(0, SHOWN)} />
              {teams.length > SHOWN && !showsAll && (
                <div className="border-t p-2 text-center">
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => {
                      setShowsAll(true);
                    }}
                  >
                    Show all {teams.length} teams
                  </Button>
                </div>
              )}
            </>
          )
        }
      </PanelBody>
    </Panel>
  );
}

function WorkloadTable({ teams }: { teams: readonly TeamWorkload[] }) {
  const largest = Math.max(...teams.map(({ open }) => open), 1);

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="border-y text-xs text-muted-foreground">
          <tr>
            <th scope="col" className="px-4 py-2 text-left font-medium">
              Team
            </th>
            <th
              scope="col"
              className="w-1/3 py-2 pr-2 text-left font-medium @max-xl:w-auto @max-xl:text-right"
            >
              Open
            </th>
            {columns.map(({ key, label }) => (
              <th key={key} scope="col" className="px-2 py-2 text-right font-medium last:pr-4 @max-xs:px-1">
                {label}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y tabular-nums">
          {teams.map((row) => {
            const name = row.team?.name ?? `${row.department.name}, no team`;
            // No filter of the list finds tickets without a team.
            const search = (more: Partial<ListSearch>) => row.team && { teamId: [row.team.id], ...more };

            return (
              <tr key={row.team?.id ?? row.department.id}>
                <th
                  scope="row"
                  className="max-w-0 min-w-28 px-4 py-2 text-left font-normal @max-xs:min-w-20 @max-xs:pr-1 @xl:w-1/3"
                >
                  <span className="block truncate">{row.team?.name ?? 'No team'}</span>
                  <span className="block truncate text-xs text-muted-foreground">{row.department.name}</span>
                </th>
                <td className="py-2 pr-2">
                  <span className="flex items-center gap-2 @max-xl:justify-end">
                    <span className="w-7 text-right font-medium">
                      <NumberLink
                        value={row.open}
                        label={`open in ${name}`}
                        search={search({ status: unfinishedStatuses }) ?? undefined}
                      />
                    </span>
                    <span aria-hidden className="flex-1 @max-xl:hidden">
                      <span
                        className="block h-2 rounded-r-sm bg-chart-1"
                        style={{ width: `${(row.open / largest) * 100}%` }}
                      />
                    </span>
                  </span>
                </td>
                {columns.map((column) => (
                  <td key={column.key} className="px-2 py-2 text-right last:pr-4 @max-xs:px-1">
                    <NumberLink
                      value={row[column.key]}
                      label={`${column.label.toLowerCase()} in ${name}`}
                      search={search(column.search) ?? undefined}
                      className={column.key === 'overdue' ? 'font-medium text-tone-danger' : undefined}
                    />
                  </td>
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
