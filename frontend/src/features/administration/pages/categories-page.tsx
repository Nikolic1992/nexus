import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { ActiveBadge } from '@/components/active-badge';
import { dataTableColumns } from '@/components/data-table/features';
import { ManagedPage } from '@/components/managed/managed-page';
import { RowButton } from '@/components/managed/row-button';
import { isYesOrNo, useManagedList } from '@/components/managed/use-managed-list';
import { Timestamp } from '@/components/timestamp';
import { NumberLink } from '@/features/tickets/components/number-link';
import { unfinishedStatuses } from '@/features/tickets/schemas/ticket.schemas';
import { isIdentifier } from '@/lib/identifier';
import { ActiveFilter } from '../components/active-filter';
import { CategoryDialog } from '../components/category-dialog';
import { DepartmentFilter } from '../components/department-filter';
import { administrationQueries } from '../queries/administration.options';
import type { ManagedCategory } from '../schemas/administration.schemas';

const helper = dataTableColumns<ManagedCategory>();

const columnsFor = (onOpen: (category: ManagedCategory) => void) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Category',
      meta: { label: 'Category' },
      cell: ({ row: { original: category }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <>
            <RowButton
              onClick={() => {
                onOpen(category);
              }}
            >
              {category.name}
            </RowButton>
            {isHere('department') && (
              <span className="block text-xs text-muted-foreground">{category.department.name}</span>
            )}
            {isHere('isActive') && !category.isActive && (
              <span className="mt-1.5 block">
                <ActiveBadge isActive={false} />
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
      size: 220,
      cell: ({ row: { original } }) => <span className="block truncate">{original.department.name}</span>,
    }),
    helper.display({
      id: 'openTickets',
      header: 'Open tickets',
      meta: { label: 'Open tickets', from: 672, align: 'end' },
      size: 120,
      cell: ({ row: { original } }) => (
        <span className="relative z-10">
          <NumberLink
            value={original.openTickets}
            label={`open tickets about ${original.name}`}
            search={{ categoryId: [original.id], status: unfinishedStatuses }}
          />
        </span>
      ),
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
      meta: { label: 'Updated', from: 900 },
      size: 140,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);

export function CategoriesPage() {
  const [list, changeList, filters] = useManagedList(['name', 'isActive', 'updatedAt'], {
    department: isIdentifier,
    active: isYesOrNo,
  });
  const [editing, setEditing] = useState<{ category: ManagedCategory | undefined }>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() =>
    columnsFor((category) => {
      setEditing({ category });
    }),
  );

  return (
    <ManagedPage
      title="Categories"
      description="What requests are about. Workflow rules and reports use them."
      creation={{
        label: 'New category',
        onCreate: () => {
          setEditing({ category: undefined });
        },
      }}
      tableId="categories"
      columns={columns}
      query={useQuery(
        administrationQueries.categories({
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
      emptyTitle="No category yet"
      emptyText="Categories are optional. They help to find and count similar requests."
    >
      {editing && (
        <CategoryDialog
          category={editing.category}
          onClose={() => {
            setEditing(undefined);
          }}
        />
      )}
    </ManagedPage>
  );
}
