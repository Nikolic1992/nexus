import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { dataTableColumns } from '@/components/data-table/features';
import { Timestamp } from '@/components/timestamp';
import { BusinessHoursDialog } from '../components/business-hours-dialog';
import { HolidaysDialog } from '../components/holidays-dialog';
import { ManagedPage } from '@/components/managed/managed-page';
import { CellButton, RowButton } from '@/components/managed/row-button';
import { slaQueries } from '../queries/sla.options';
import type { BusinessHours } from '../schemas/sla.schemas';
import { useManagedList } from '@/components/managed/use-managed-list';
import { describeWeek } from '../working-time';

const helper = dataTableColumns<BusinessHours>();

type Open = (task: 'edit' | 'holidays', hours: BusinessHours) => void;

const columnsFor = (open: Open) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Hours',
      meta: { label: 'Hours' },
      cell: ({ row: { original: hours }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <>
            <RowButton
              onClick={() => {
                open('edit', hours);
              }}
            >
              {hours.name}
            </RowButton>
            {isHere('week') && (
              <span className="block text-xs text-muted-foreground">{describeWeek(hours.periods)}</span>
            )}
            {isHere('holidays') && (
              <span className="block text-xs">
                <HolidaysButton hours={hours} open={open} />
              </span>
            )}
          </>
        );
      },
    }),
    helper.display({
      id: 'week',
      header: 'Week',
      meta: { label: 'Week', from: 672 },
      size: 300,
      cell: ({ row: { original } }) => <span className="tabular-nums">{describeWeek(original.periods)}</span>,
    }),
    helper.display({
      id: 'holidays',
      header: 'Holidays',
      meta: { label: 'Holidays', from: 672 },
      size: 130,
      cell: ({ row: { original } }) => <HolidaysButton hours={original} open={open} />,
    }),
    helper.display({
      id: 'policies',
      header: 'Used by',
      meta: { label: 'Used by', from: 860 },
      size: 120,
      cell: ({ row: { original } }) =>
        original.policyCount === 0 ? (
          <span className="text-muted-foreground">Nothing</span>
        ) : (
          `${original.policyCount} ${original.policyCount === 1 ? 'policy' : 'policies'}`
        ),
    }),
    helper.accessor('updatedAt', {
      header: 'Updated',
      meta: { label: 'Updated', from: 1000 },
      size: 130,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);

function HolidaysButton({ hours, open }: { hours: BusinessHours; open: Open }) {
  const count = hours.holidays.length;
  const text = count === 0 ? 'Add holidays' : `${count} ${count === 1 ? 'holiday' : 'holidays'}`;

  return (
    <CellButton
      label={`${text}, ${hours.name}`}
      onClick={() => {
        open('holidays', hours);
      }}
    >
      {text}
    </CellButton>
  );
}

export function BusinessHoursPage() {
  const [list, changeList] = useManagedList(['name', 'updatedAt']);
  const query = useQuery(slaQueries.businessHoursList(list));
  const [task, setTask] = useState<{ kind: 'edit' | 'holidays'; hours: BusinessHours | undefined }>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() =>
    columnsFor((kind, hours) => {
      setTask({ kind, hours });
    }),
  );
  const zone = query.data?.items[0]?.timeZone;
  const close = () => {
    setTask(undefined);
  };

  return (
    <ManagedPage
      title="Business hours"
      description={`Working time in which SLA targets are measured${zone ? `, in the time zone ${zone}` : ''}.`}
      creation={{
        label: 'New hours',
        onCreate: () => {
          setTask({ kind: 'edit', hours: undefined });
        },
      }}
      tableId="business-hours"
      columns={columns}
      query={query}
      list={list}
      onListChange={changeList}
      emptyTitle="No business hours yet"
      emptyText="An SLA policy needs them to know when time passes."
    >
      {task?.kind === 'edit' && <BusinessHoursDialog hours={task.hours} onClose={close} />}
      {task?.kind === 'holidays' && task.hours && <HolidaysDialog hours={task.hours} onClose={close} />}
    </ManagedPage>
  );
}
