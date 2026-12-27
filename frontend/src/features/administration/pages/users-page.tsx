import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { ActiveBadge } from '@/components/active-badge';
import { Avatar } from '@/components/avatar';
import { dataTableColumns } from '@/components/data-table/features';
import { FilterMenu } from '@/components/filter-menu';
import { ManagedPage } from '@/components/managed/managed-page';
import { RowButton } from '@/components/managed/row-button';
import { isText, isYesOrNo, only, useManagedList } from '@/components/managed/use-managed-list';
import { SearchBox } from '@/components/search-box';
import { Timestamp } from '@/components/timestamp';
import { roleLabel } from '@/features/auth/labels';
import { ActiveFilter } from '../components/active-filter';
import { UserDialog } from '../components/user-dialog';
import { administrationQueries } from '../queries/administration.options';
import { type ManagedUser, roleNames } from '../schemas/administration.schemas';

const helper = dataTableColumns<ManagedUser>();
const rolesOf = ({ roles }: ManagedUser) => roles.map(roleLabel).join(', ') || 'None';
const teamsOf = ({ teams }: ManagedUser) => teams.map(({ name }) => name).join(', ');

const columnsFor = (onOpen: (user: ManagedUser) => void) =>
  helper.columns([
    helper.accessor('displayName', {
      id: 'name',
      header: 'Name',
      meta: { label: 'Name' },
      cell: ({ row: { original: user }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <span className="flex items-start gap-2.5">
            <Avatar name={user.displayName} className="mt-0.5" />
            <span className="min-w-0">
              {user.mayChange ? (
                <RowButton
                  onClick={() => {
                    onOpen(user);
                  }}
                >
                  {user.displayName}
                </RowButton>
              ) : (
                <span className="block truncate font-medium">{user.displayName}</span>
              )}
              <span className="block truncate text-xs text-muted-foreground">{user.email}</span>
              {isHere('roles') && <span className="block text-xs">{rolesOf(user)}</span>}
              {isHere('teams') && user.teams.length > 0 && (
                <span className="block text-xs text-muted-foreground">{teamsOf(user)}</span>
              )}
              {isHere('isActive') && !user.isActive && (
                <span className="mt-1.5 block">
                  <ActiveBadge isActive={false} />
                </span>
              )}
            </span>
          </span>
        );
      },
    }),
    helper.display({
      id: 'roles',
      header: 'Role',
      meta: { label: 'Role', from: 672 },
      size: 130,
      cell: ({ row: { original } }) => rolesOf(original),
    }),
    helper.display({
      id: 'teams',
      header: 'Teams',
      meta: { label: 'Teams', from: 800 },
      size: 260,
      cell: ({ row: { original } }) =>
        original.teams.length > 0 ? (
          <span className="block truncate" title={teamsOf(original)}>
            {teamsOf(original)}
          </span>
        ) : (
          <span className="text-muted-foreground">–</span>
        ),
    }),
    helper.accessor('isActive', {
      header: 'Status',
      meta: { label: 'Status', from: 672 },
      size: 130,
      sortDescFirst: true,
      cell: ({ getValue }) => <ActiveBadge isActive={getValue()} />,
    }),
    helper.accessor('createdAt', {
      header: 'Registered',
      meta: { label: 'Registered', from: 1000 },
      size: 140,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);

const isRole = (value: string) => roleNames.some((name) => name === value);

export function UsersPage() {
  const [list, changeList, filters] = useManagedList(['name', 'email', 'isActive', 'createdAt'], {
    search: isText,
    role: isRole,
    active: isYesOrNo,
  });
  const [user, setUser] = useState<ManagedUser>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() => columnsFor(setUser));

  return (
    <ManagedPage
      title="Users"
      description="People create their own account and start as requesters. Give them a role here, and a team under Teams. You can change people who have no more access than you."
      tableId="users"
      columns={columns}
      query={useQuery(
        administrationQueries.users({
          ...list,
          search: filters.search[0],
          role: filters.role,
          isActive: filters.active[0],
        }),
      )}
      list={list}
      onListChange={changeList}
      isFiltered={Object.values(filters).some((values) => values.length > 0)}
      toolbar={
        <>
          <SearchBox
            value={filters.search[0] ?? ''}
            label="Search users"
            placeholder="Name or email"
            onSearch={(text) => {
              changeList({}, { search: only(text) }, { replace: true });
            }}
          />
          <FilterMenu
            label="Role"
            options={roleNames.map((name) => ({ value: name, label: roleLabel(name) }))}
            selected={filters.role}
            onChange={(role) => {
              changeList({}, { role });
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
      emptyTitle="Nobody here"
      emptyText="People appear as soon as they have registered."
    >
      {user && (
        <UserDialog
          user={user}
          onClose={() => {
            setUser(undefined);
          }}
        />
      )}
    </ManagedPage>
  );
}
