import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import { useCurrentUser } from '@/features/auth/current-user';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { ApiError } from '@/lib/api';
import { formatDays } from '@/lib/format';
import { ActivityPanel } from '../components/activity-panel';
import { DepartmentPanel, PriorityPanel, StatusPanel } from '../components/breakdown-panels';
import { KeyFigures } from '../components/key-figures';
import { PerformancePanel } from '../components/performance-panel';
import { PeriodFilter } from '../components/period-filter';
import { TicketPanel } from '../components/ticket-panel';
import { CreatedResolvedPanel, ResolutionTimePanel } from '../components/trend-panels';
import { WorkloadPanel } from '../components/workload-panel';
import { DEFAULT_PERIOD, type Period, periodTitle, readPeriod, writePeriod } from '../period';
import { dashboardQueries } from '../queries/dashboard.options';

export function OverviewPage() {
  const { permissions } = useCurrentUser();
  const isStaff = permissions.includes('tickets.update');
  const [params, setParams] = useSearchParams();
  const period = readPeriod(params);
  const { data: summary, error, isPlaceholderData } = useQuery(dashboardQueries.summary(period));
  const days = isPlaceholderData ? undefined : summary?.period;
  // An old or edited link can name days that the server does not accept. One message says it for all reports.
  const isRefused = error instanceof ApiError && error.status === 400;

  return (
    <Page
      title="Overview"
      wide
      description={
        days
          ? `${formatDays(days.from, days.to)}, ${placeOf(days.timeZone)} time`
          : error
            ? undefined
            : 'Loading…'
      }
      actions={
        <PeriodFilter
          period={period}
          shown={summary?.period}
          onChange={(next) => {
            setParams(writePeriod(next));
          }}
        />
      }
    >
      {/* Panels stand beside each other according to the room there is, which the sidebar changes too. */}
      <div className="@container space-y-8">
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
                setParams(writePeriod(DEFAULT_PERIOD));
              }}
            >
              Show the last 30 days
            </Button>
          </div>
        ) : (
          <>
            <KeyFigures period={period} />
            <PeriodReports period={period} showsPerformance={permissions.includes('reports.read')} />
          </>
        )}
        <CurrentWork isStaff={isStaff} />
      </div>
    </Page>
  );
}

function PeriodReports({ period, showsPerformance }: { period: Period; showsPerformance: boolean }) {
  return (
    <section aria-labelledby="period-heading">
      <h2 id="period-heading" className="mb-3 text-lg font-semibold">
        Trends{' '}
        <span className="text-sm font-normal text-muted-foreground">{periodTitle(period).toLowerCase()}</span>
      </h2>
      <div className="grid gap-4 @4xl:grid-cols-6">
        <CreatedResolvedPanel period={period} className="@4xl:col-span-4" />
        <StatusPanel period={period} className="@4xl:col-span-2" />
        <ResolutionTimePanel period={period} className="@4xl:col-span-4" />
        <div className="grid grid-rows-[auto_1fr] gap-4 @4xl:col-span-2">
          <PriorityPanel period={period} />
          <DepartmentPanel period={period} />
        </div>
        {showsPerformance && <PerformancePanel period={period} className="@container @4xl:col-span-6" />}
      </div>
    </section>
  );
}

function CurrentWork({ isStaff }: { isStaff: boolean }) {
  return (
    <section aria-labelledby="now-heading">
      <h2 id="now-heading" className="mb-3 text-lg font-semibold">
        Current work
      </h2>
      <div className="grid gap-4 @4xl:grid-cols-6">
        <div
          className={`grid content-start gap-4 @4xl:col-span-6 ${isStaff ? '@4xl:grid-cols-3' : '@4xl:grid-cols-2'}`}
        >
          {isStaff ? (
            <>
              <TicketPanel
                title="Assigned to me"
                description="Highest priority first"
                search={{ view: 'mine', status: unfinishedStatuses, sort: '-priority' }}
                emptyText="Nothing is assigned to you."
                detail="status"
              />
              <TicketPanel
                title="Urgent tickets"
                description="Open, of critical or high priority"
                search={{ priority: ['Critical', 'High'], status: unfinishedStatuses, sort: '-priority' }}
                emptyText="No urgent ticket is open."
                detail="assignee"
              />
            </>
          ) : (
            <TicketPanel
              title="My open tickets"
              description="Last updated first"
              search={{ status: unfinishedStatuses }}
              emptyText="You have no open tickets."
              detail="status"
            />
          )}
          <TicketPanel
            title={isStaff ? 'Upcoming due dates' : 'Upcoming deadlines'}
            description="Due within the next seven days"
            search={{ dueSoon: true, sort: 'dueAt' }}
            emptyText="Nothing is due in the next seven days."
            detail="dueDate"
          />
        </div>
        {isStaff && (
          <>
            <TicketPanel
              title="SLA breaches"
              description="Open and past a deadline, longest first"
              search={{ sla: ['Breached'], sort: 'slaDueAt' }}
              emptyText="No open ticket has missed its deadline."
              detail="sla"
              className="@4xl:col-span-3"
            />
            <TicketPanel
              title="Next SLA deadlines"
              description="First response or resolution, soonest first"
              search={{ sla: ['AtRisk', 'OnTrack'], sort: 'slaDueAt' }}
              emptyText="No SLA clock is running."
              detail="sla"
              className="@4xl:col-span-3"
            />
          </>
        )}
        {isStaff && <WorkloadPanel className="@container @4xl:col-span-4 @4xl:self-start" />}
        <ActivityPanel className={isStaff ? '@4xl:col-span-2' : '@4xl:col-span-6'} />
      </div>
    </section>
  );
}

/** "Europe/Belgrade" becomes "Belgrade". */
function placeOf(timeZone: string): string {
  return timeZone.split('/').at(-1)?.replaceAll('_', ' ') ?? timeZone;
}
