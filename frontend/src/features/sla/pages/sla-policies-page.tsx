import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { dataTableColumns } from '@/components/data-table/features';
import { Timestamp } from '@/components/timestamp';
import { ManagedPage } from '@/components/managed/managed-page';
import { PolicyDialog } from '../components/policy-dialog';
import { ProblemNote } from '@/components/managed/problem-note';
import { RowButton } from '@/components/managed/row-button';
import { rangeOf } from '../labels';
import { slaQueries } from '../queries/sla.options';
import type { SlaPolicy } from '../schemas/sla.schemas';
import { useManagedList } from '@/components/managed/use-managed-list';

const helper = dataTableColumns<SlaPolicy>();

const columnsFor = (onEdit: (policy: SlaPolicy) => void) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Policy',
      meta: { label: 'Policy' },
      cell: ({ row: { original: policy }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);
        const problems = new Set(policy.escalations.flatMap(({ problem }) => problem ?? []));

        return (
          <>
            <RowButton
              onClick={() => {
                onEdit(policy);
              }}
            >
              {policy.name}
            </RowButton>
            <span className="block text-xs text-muted-foreground">
              {isHere('department') && `${departmentOf(policy)} · `}
              {isHere('businessHours') && `${policy.businessHours.name} · `}
              {policy.escalations.length === 0
                ? 'No escalation'
                : `${policy.escalations.length} ${policy.escalations.length === 1 ? 'escalation' : 'escalations'}`}
            </span>
            {[...problems].map((problem) => (
              <ProblemNote key={problem}>{problem}</ProblemNote>
            ))}
          </>
        );
      },
    }),
    helper.accessor('department', {
      header: 'Department',
      meta: { label: 'Department', from: 672 },
      size: 200,
      cell: ({ row: { original } }) => <span className="block truncate">{departmentOf(original)}</span>,
    }),
    helper.accessor('businessHours', {
      header: 'Business hours',
      meta: { label: 'Business hours', from: 860 },
      size: 170,
      cell: ({ getValue }) => <span className="block truncate">{getValue().name}</span>,
    }),
    helper.display({
      id: 'firstResponse',
      header: 'First response',
      meta: { label: 'First response', from: 1000 },
      size: 150,
      cell: ({ row: { original } }) => (
        <span className="tabular-nums">{rangeOf(original.targets, 'firstResponseMinutes')}</span>
      ),
    }),
    helper.display({
      id: 'resolution',
      header: 'Resolution',
      meta: { label: 'Resolution', from: 1000 },
      size: 150,
      cell: ({ row: { original } }) => (
        <span className="tabular-nums">{rangeOf(original.targets, 'resolutionMinutes')}</span>
      ),
    }),
    helper.accessor('updatedAt', {
      header: 'Updated',
      meta: { label: 'Updated', from: 1130 },
      size: 130,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);

export function SlaPoliciesPage() {
  const [list, changeList] = useManagedList(['name', 'department', 'businessHours', 'updatedAt']);
  const [editing, setEditing] = useState<{ policy: SlaPolicy | undefined }>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() =>
    columnsFor((policy) => {
      setEditing({ policy });
    }),
  );

  return (
    <ManagedPage
      title="SLA policies"
      description="How quickly each department answers and resolves, and what happens when it is late."
      creation={{
        label: 'New policy',
        onCreate: () => {
          setEditing({ policy: undefined });
        },
      }}
      tableId="sla-policies"
      columns={columns}
      query={useQuery(slaQueries.policies(list))}
      list={list}
      onListChange={changeList}
      emptyTitle="No policy yet"
      emptyText="Without one, no ticket has a deadline. The first policy measures open tickets from the moment it is created."
    >
      {editing && (
        <PolicyDialog
          policy={editing.policy}
          onClose={() => {
            setEditing(undefined);
          }}
        />
      )}
    </ManagedPage>
  );
}

function departmentOf({ department }: SlaPolicy): string {
  return department?.name ?? 'All other departments';
}
