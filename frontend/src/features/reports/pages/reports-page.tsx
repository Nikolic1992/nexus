import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router';
import { Page } from '@/components/layout/page';
import { useManagedList } from '@/components/managed/use-managed-list';
import { Button } from '@/components/ui/button';
import { PeriodFilter } from '@/features/dashboard/components/period-filter';
import {
  DEFAULT_PERIOD,
  type Period,
  placeOf,
  presets,
  readPeriod,
  writePeriod,
} from '@/features/dashboard/period';
import { isDay } from '@/features/tickets/list-search';
import { ApiError } from '@/lib/api';
import { formatDays } from '@/lib/format';
import { AgentTable } from '../components/agent-table';
import { ServiceTable } from '../components/service-table';
import { BacklogPanel, SlaPanel } from '../components/trend-panels';
import { reportQueries } from '../queries/report.options';

const groupings = [
  { value: 'department', label: 'Departments', groupBy: 'Department' },
  { value: 'team', label: 'Teams', groupBy: 'Team' },
  { value: 'category', label: 'Categories', groupBy: 'Category' },
  { value: 'agent', label: 'Agents', groupBy: undefined },
] as const;

const serviceSorting = [
  '-resolved',
  'name',
  'created',
  'averageResolution',
  'firstResponse',
  'resolution',
  'open',
];
const agentSorting = ['-resolved', 'name', 'averageResolution', 'open'];

export function ReportsPage() {
  const [params] = useSearchParams();
  const period = readPeriod(params);
  const grouping = groupings.find(({ value }) => value === params.get('by')) ?? groupings[0];
  const [list, changeList] = useManagedList(grouping.groupBy ? serviceSorting : agentSorting, {
    by: (value) => groupings.some((other) => other.value === value),
    range: (value) => presets.some((preset) => preset.value === value),
    from: isDay,
    to: isDay,
  });
  const { data: trends, error, isPlaceholderData } = useQuery(reportQueries.trends(period));
  const days = isPlaceholderData ? undefined : trends?.period;
  // An old or edited link can name days that the server does not accept. One message says it for all reports.
  const isRefused = error instanceof ApiError && error.status === 400;

  function changePeriod(next: Period) {
    const address = writePeriod(next);
    changeList(
      {},
      { range: address.getAll('range'), from: address.getAll('from'), to: address.getAll('to') },
    );
  }

  return (
    <Page
      title="Reports"
      wide
      description={
        days
          ? `The tickets of your departments, ${formatDays(days.from, days.to)}, ${placeOf(days.timeZone)} time`
          : 'The tickets of your departments'
      }
      actions={<PeriodFilter period={period} shown={trends?.period} onChange={changePeriod} />}
    >
      {isRefused ? (
        <div role="alert" className="rounded-lg border bg-card p-4">
          <p className="font-medium">These days cannot be shown</p>
          <p className="mt-0.5 text-sm text-muted-foreground">
            {Object.values(error.fieldErrors).flat()[0] ?? error.detail}
          </p>
          <Button
            variant="outline"
            size="sm"
            className="mt-3"
            onClick={() => {
              changePeriod(DEFAULT_PERIOD);
            }}
          >
            Show the last 30 days
          </Button>
        </div>
      ) : (
        <div className="@container space-y-8">
          <section aria-labelledby="trends-heading">
            <h2 id="trends-heading" className="sr-only">
              Trends
            </h2>
            <div className="grid gap-4 @4xl:grid-cols-2">
              <BacklogPanel period={period} />
              <SlaPanel period={period} />
            </div>
          </section>
          <section aria-labelledby="comparison-heading">
            <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
              <h2 id="comparison-heading" className="text-lg font-semibold">
                Comparison
              </h2>
              <div role="group" aria-label="Compare" className="flex flex-wrap rounded-md bg-muted p-0.5">
                {groupings.map(({ value, label }) => (
                  <button
                    key={value}
                    type="button"
                    aria-pressed={grouping.value === value}
                    className="h-7 rounded-[5px] px-2.5 text-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring aria-pressed:bg-card aria-pressed:font-medium aria-pressed:text-foreground aria-pressed:shadow-xs dark:aria-pressed:bg-accent"
                    onClick={() => {
                      changeList({ sort: '-resolved' }, { by: value === 'department' ? [] : [value] });
                    }}
                  >
                    {label}
                  </button>
                ))}
              </div>
            </div>
            {grouping.groupBy ? (
              <ServiceTable
                key={grouping.groupBy}
                period={period}
                groupBy={grouping.groupBy}
                list={list}
                onListChange={changeList}
              />
            ) : (
              <AgentTable period={period} list={list} onListChange={changeList} />
            )}
          </section>
        </div>
      )}
    </Page>
  );
}
