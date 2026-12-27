import { useQuery } from '@tanstack/react-query';
import { PriorityMark, TicketStatusBadge } from '@/features/tickets/components/ticket-badges';
import { statusLabels } from '@/features/tickets/labels';
import { ticketPriorities, ticketStatuses } from '@/features/tickets/schemas/ticket.schemas';
import type { z } from '@/lib/zod';
import type { Period } from '../period';
import { dashboardQueries } from '../queries/dashboard.options';
import type { breakdownsSchema } from '../schemas/dashboard.schemas';
import { BarList, type BarItem } from './bar-list';
import { Panel, PanelBody, PanelEmpty } from './panel';

type Breakdowns = z.infer<typeof breakdownsSchema>;

interface BreakdownProps {
  period: Period;
  className?: string;
}

const byStatus = ({ statuses }: Breakdowns): BarItem[] =>
  ticketStatuses.map((status) => ({
    key: status,
    label: <TicketStatusBadge status={status} />,
    name: statusLabels[status].label,
    count: statuses.find((entry) => entry.status === status)?.count ?? 0,
    search: { status: [status] },
  }));

const byPriority = ({ priorities }: Breakdowns): BarItem[] =>
  ticketPriorities.map((priority) => ({
    key: priority,
    label: <PriorityMark priority={priority} />,
    name: priority,
    count: priorities.find((entry) => entry.priority === priority)?.count ?? 0,
    search: { priority: [priority] },
  }));

const byDepartment = ({ departments }: Breakdowns): BarItem[] =>
  departments.map(({ department, count }) => ({
    key: department.id,
    label: department.name,
    name: department.name,
    count,
    search: { departmentId: [department.id] },
  }));

export function StatusPanel(props: BreakdownProps) {
  return <Breakdown title="By status" select={byStatus} {...props} />;
}

export function PriorityPanel(props: BreakdownProps) {
  return <Breakdown title="By priority" select={byPriority} {...props} />;
}

export function DepartmentPanel(props: BreakdownProps) {
  return <Breakdown title="By department" select={byDepartment} {...props} />;
}

function Breakdown({
  title,
  select,
  period,
  className,
}: BreakdownProps & { title: string; select: (data: Breakdowns) => BarItem[] }) {
  return (
    <Panel title={title} description="Tickets opened in the period, as they are now" className={className}>
      <PanelBody
        query={useQuery(dashboardQueries.breakdowns(period))}
        loadingLabel={`Loading tickets ${title.toLowerCase()}`}
      >
        {(data) =>
          data.total === 0 ? (
            <PanelEmpty>No ticket was opened in this period.</PanelEmpty>
          ) : (
            <BarList
              total={data.total}
              items={select(data).map((item) => ({
                ...item,
                search: { ...item.search, createdFrom: data.period.from, createdTo: data.period.to },
              }))}
            />
          )
        }
      </PanelBody>
    </Panel>
  );
}
