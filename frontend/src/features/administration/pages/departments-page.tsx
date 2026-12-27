import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { ActiveBadge } from '@/components/active-badge';
import { dataTableColumns } from '@/components/data-table/features';
import { ManagedPage } from '@/components/managed/managed-page';
import { RowButton } from '@/components/managed/row-button';
import { isYesOrNo, useManagedList } from '@/components/managed/use-managed-list';
import { Timestamp } from '@/components/timestamp';
import { useCurrentUser } from '@/features/auth/current-user';
import { NumberLink } from '@/features/tickets/components/number-link';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { ActiveFilter } from '../components/active-filter';
import { DepartmentDialog } from '../components/department-dialog';
import { counted } from '../labels';
import { administrationQueries } from '../queries/administration.options';
import type { ManagedDepartment } from '../schemas/administration.schemas';

const helper = dataTableColumns<ManagedDepartment>();

const columnsFor = (onOpen: ((department: ManagedDepartment) => void) | undefined) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Department',
      meta: { label: 'Department' },
      cell: ({ row: { original: department }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <>
            {onOpen ? (
              <RowButton
                onClick={() => {
                  onOpen(department);
                }}
              >
                {department.name}
              </RowButton>
            ) : (
              <span className="block truncate font-medium">{department.name}</span>
            )}
            {department.description && (
              <span className="block truncate text-xs text-muted-foreground" title={department.description}>
                {department.description}
              </span>
            )}
            {isHere('teams') && (
              <span className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
                {!department.isActive && <ActiveBadge isActive={false} />}
                <TeamsLink department={department} />
                <OpenTickets department={department} />
              </span>
            )}
          </>
        );
      },
    }),
    helper.accessor('key', {
      header: 'Code',
      meta: { label: 'Code', from: 800 },
      size: 100,
      cell: ({ getValue }) => getValue(),
    }),
    helper.display({
      id: 'teams',
      header: 'Teams and people',
      meta: { label: 'Teams and people', from: 672 },
      size: 190,
      cell: ({ row: { original } }) => <TeamsLink department={original} />,
    }),
    helper.display({
      id: 'openTickets',
      header: 'Open tickets',
      meta: { label: 'Open tickets', from: 672, align: 'end' },
      size: 120,
      cell: ({ row: { original } }) => <OpenTickets department={original} isNumber />,
    }),
    helper.accessor('isActive', {
      header: 'Status',
      meta: { label: 'Status', from: 672 },
      size: 130,
      sortDescFirst: true,
      cell: ({ getValue }) => <ActiveBadge isActive={getValue()} />,
    }),
    helper.accessor('updatedAt', {
      header: 'Updated',
      meta: { label: 'Updated', from: 1000 },
      size: 140,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);

function TeamsLink({ department }: { department: ManagedDepartment }) {
  const text = `${counted(department.teams, 'team')}, ${counted(department.people, 'person', 'people')}`;

  return (
    <Link
      to={`/teams?department=${department.id}`}
      aria-label={`${text} in ${department.name}`}
      className="relative z-10 rounded-sm text-primary underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
    >
      {text}
    </Link>
  );
}

function OpenTickets({
  department,
  isNumber = false,
}: {
  department: ManagedDepartment;
  isNumber?: boolean;
}) {
  return (
    <span className="relative z-10">
      <NumberLink
        value={department.openTickets}
        label={`open tickets of ${department.name}`}
        search={{ departmentId: [department.id], status: unfinishedStatuses }}
      />
      {!isNumber && ' open'}
    </span>
  );
}

export function DepartmentsPage() {
  const mayManage = useCurrentUser().permissions.includes('departments.manage');
  const [list, changeList, filters] = useManagedList(['name', 'key', 'isActive', 'updatedAt'], {
    active: isYesOrNo,
  });
  const [editing, setEditing] = useState<{ department: ManagedDepartment | undefined }>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() =>
    columnsFor(
      mayManage
        ? (department) => {
            setEditing({ department });
          }
        : undefined,
    ),
  );

  return (
    <ManagedPage
      title="Departments"
      description={
        mayManage
          ? 'Where people send their requests. Each department has its own teams, categories and tickets.'
          : 'The departments whose tickets you work on.'
      }
      creation={
        mayManage
          ? {
              label: 'New department',
              onCreate: () => {
                setEditing({ department: undefined });
              },
            }
          : undefined
      }
      tableId="departments"
      columns={columns}
      query={useQuery(administrationQueries.departments({ ...list, isActive: filters.active[0] }))}
      list={list}
      onListChange={changeList}
      isFiltered={filters.active.length > 0}
      toolbar={
        <ActiveFilter
          value={filters.active[0]}
          onChange={(active) => {
            changeList({}, { active });
          }}
        />
      }
      emptyTitle={mayManage ? 'No department yet' : 'You are in no department'}
      emptyText={
        mayManage
          ? 'Create one, so that people can open tickets.'
          : 'You belong to a department through its teams. An administrator can add you to one.'
      }
    >
      {editing && (
        <DepartmentDialog
          department={editing.department}
          onClose={() => {
            setEditing(undefined);
          }}
        />
      )}
    </ManagedPage>
  );
}
