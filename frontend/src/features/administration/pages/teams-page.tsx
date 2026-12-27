import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { ActiveBadge } from '@/components/active-badge';
import { dataTableColumns } from '@/components/data-table/features';
import { ManagedPage } from '@/components/managed/managed-page';
import { CellButton, RowButton } from '@/components/managed/row-button';
import { isYesOrNo, useManagedList } from '@/components/managed/use-managed-list';
import { Timestamp } from '@/components/timestamp';
import { useCurrentUser } from '@/features/auth/current-user';
import { NumberLink } from '@/features/tickets/components/number-link';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { isIdentifier } from '@/lib/identifier';
import { ActiveFilter } from '../components/active-filter';
import { DepartmentFilter } from '../components/department-filter';
import { MembersDialog } from '../components/members-dialog';
import { TeamDialog } from '../components/team-dialog';
import { counted } from '../labels';
import { administrationQueries } from '../queries/administration.options';
import type { ManagedTeam } from '../schemas/administration.schemas';

const helper = dataTableColumns<ManagedTeam>();

type Task = 'edit' | 'members';
type Open = (task: Task, team: ManagedTeam) => void;

const columnsFor = (open: Open, mayManage: boolean) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Team',
      meta: { label: 'Team' },
      cell: ({ row: { original: team }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <>
            {mayManage ? (
              <RowButton
                onClick={() => {
                  open('edit', team);
                }}
              >
                {team.name}
              </RowButton>
            ) : (
              <span className="block truncate font-medium">{team.name}</span>
            )}
            {isHere('department') && (
              <span className="block text-xs text-muted-foreground">{team.department.name}</span>
            )}
            {isHere('members') && (
              <span className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
                {!team.isActive && <ActiveBadge isActive={false} />}
                <MembersButton team={team} open={open} />
                <OpenTickets team={team} isNumber={false} />
              </span>
            )}
          </>
        );
      },
    }),
    helper.display({
      id: 'department',
      header: 'Department',
      meta: { label: 'Department', from: 672 },
      size: 190,
      cell: ({ row: { original } }) => <span className="block truncate">{original.department.name}</span>,
    }),
    helper.display({
      id: 'members',
      header: 'People',
      meta: { label: 'People', from: 672 },
      size: 120,
      cell: ({ row: { original } }) => <MembersButton team={original} open={open} />,
    }),
    helper.display({
      id: 'openTickets',
      header: 'Open tickets',
      meta: { label: 'Open tickets', from: 672, align: 'end' },
      size: 120,
      cell: ({ row: { original } }) => <OpenTickets team={original} />,
    }),
    helper.accessor('isActive', {
      header: 'Status',
      meta: { label: 'Status', from: 800 },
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

function MembersButton({ team, open }: { team: ManagedTeam; open: Open }) {
  const people = counted(team.members, 'person', 'people');

  return (
    <CellButton
      label={`${people} in ${team.name}`}
      onClick={() => {
        open('members', team);
      }}
    >
      {people}
    </CellButton>
  );
}

function OpenTickets({ team, isNumber = true }: { team: ManagedTeam; isNumber?: boolean }) {
  return (
    <span className="relative z-10">
      <NumberLink
        value={team.openTickets}
        label={`open tickets of ${team.name}`}
        search={{ teamId: [team.id], status: unfinishedStatuses }}
      />
      {!isNumber && ' open'}
    </span>
  );
}

export function TeamsPage() {
  const mayManage = useCurrentUser().permissions.includes('departments.manage');
  const [list, changeList, filters] = useManagedList(['name', 'isActive', 'updatedAt'], {
    department: isIdentifier,
    active: isYesOrNo,
  });
  const [task, setTask] = useState<{ kind: Task; team: ManagedTeam | undefined }>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() =>
    columnsFor((kind, team) => {
      setTask({ kind, team });
    }, mayManage),
  );
  const close = () => {
    setTask(undefined);
  };

  return (
    <ManagedPage
      title="Teams"
      description={
        mayManage
          ? 'Teams share out the work of a department. Whoever is in one sees all tickets of that department.'
          : 'The teams of your departments, and who is in them.'
      }
      creation={
        mayManage
          ? {
              label: 'New team',
              onCreate: () => {
                setTask({ kind: 'edit', team: undefined });
              },
            }
          : undefined
      }
      tableId="teams"
      columns={columns}
      query={useQuery(
        administrationQueries.teams({
          ...list,
          departmentId: filters.department[0],
          isActive: filters.active[0],
        }),
      )}
      list={list}
      onListChange={changeList}
      isFiltered={filters.department.length + filters.active.length > 0}
      toolbar={
        <>
          <DepartmentFilter
            value={filters.department[0]}
            onChange={(department) => {
              changeList({}, { department });
            }}
          />
          <ActiveFilter
            value={filters.active[0]}
            onChange={(active) => {
              changeList({}, { active });
            }}
          />
        </>
      }
      emptyTitle={mayManage ? 'No team yet' : 'You are in no team'}
      emptyText={
        mayManage
          ? 'Create one for each group of people who share their work.'
          : 'An administrator can add you to one.'
      }
    >
      {task?.kind === 'edit' && <TeamDialog team={task.team} onClose={close} />}
      {task?.kind === 'members' && task.team && (
        <MembersDialog team={task.team} mayManage={mayManage} onClose={close} />
      )}
    </ManagedPage>
  );
}
