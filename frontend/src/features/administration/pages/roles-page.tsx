import { useQuery } from '@tanstack/react-query';
import { CheckIcon, PencilIcon } from 'lucide-react';
import { useState } from 'react';
import { DataTable } from '@/components/data-table/data-table';
import { dataTableColumns } from '@/components/data-table/features';
import { useDataTable } from '@/components/data-table/use-data-table';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import { permissionLabel, roleLabel } from '@/features/auth/labels';
import { RoleDialog } from '../components/role-dialog';
import { counted, reachLabels } from '../labels';
import { administrationQueries } from '../queries/administration.options';
import { type Role, roleNames } from '../schemas/administration.schemas';

/** One permission, and which roles have it. */
interface PermissionRow {
  permission: string;
  roles: readonly Role[];
}

const helper = dataTableColumns<PermissionRow>();

const columns = helper.columns([
  helper.accessor('permission', {
    header: 'Permission',
    meta: { label: 'Permission' },
    cell: ({ getValue }) => permissionLabel(getValue()),
  }),
  ...roleNames.map((name) =>
    helper.display({
      id: name,
      header: roleLabel(name),
      meta: { label: roleLabel(name) },
      size: 112,
      cell: ({ row: { original } }) => (
        <Mark role={original.roles.find((role) => role.name === name)} permission={original.permission} />
      ),
    }),
  ),
]);

function Mark({ role, permission }: { role: Role | undefined; permission: string }) {
  if (role?.permissions.includes(permission)) {
    return (
      <>
        <CheckIcon aria-hidden className="size-4 text-tone-success-solid" />
        <span className="sr-only">Yes</span>
      </>
    );
  }

  return (
    <span className="text-muted-foreground">
      <span aria-hidden>–</span>
      <span className="sr-only">No</span>
    </span>
  );
}

const none: Role[] = [];

export function RolesPage() {
  const query = useQuery(administrationQueries.roles());
  const roles = query.data ?? none;
  const [role, setRole] = useState<Role>();
  const model = useDataTable<PermissionRow>({
    id: 'role-permissions',
    columns,
    rows: [...new Set(roles.flatMap(({ allowed }) => allowed))].map((permission) => ({ permission, roles })),
    getRowId: ({ permission }) => permission,
    compactBelow: 0,
  });

  return (
    <Page
      title="Roles"
      wide
      description="Everybody has one role. It decides what they can do, and their teams decide where."
    >
      {roles.length > 0 && (
        <ul className="mb-6 grid gap-3 sm:grid-cols-2 lg:grid-cols-3 2xl:grid-cols-5">
          {roles.map((item) => (
            <li key={item.name} className="flex flex-col rounded-lg border bg-card p-4">
              <h2 className="font-medium">{roleLabel(item.name)}</h2>
              <p className="mt-0.5 flex-1 text-sm text-muted-foreground">
                {reachLabels[item.reach]}
                <span className="block">{counted(item.people, 'person', 'people')}</span>
              </p>
              {item.mayChange ? (
                <Button
                  variant="outline"
                  size="xs"
                  className="mt-3 self-start"
                  aria-label={`Change permissions of ${roleLabel(item.name)}`}
                  onClick={() => {
                    setRole(item);
                  }}
                >
                  <PencilIcon aria-hidden />
                  Change
                </Button>
              ) : (
                <p className="mt-3 text-xs text-muted-foreground">
                  {item.name === 'SuperAdmin' ? 'Always has every permission' : 'You cannot change this role'}
                </p>
              )}
            </li>
          ))}
        </ul>
      )}
      <DataTable
        model={model}
        label="Permissions by role"
        query={query}
        loadingLabel="Loading roles"
        empty={<p className="text-muted-foreground">There are no roles.</p>}
      />
      {role && (
        <RoleDialog
          role={role}
          onClose={() => {
            setRole(undefined);
          }}
        />
      )}
    </Page>
  );
}
