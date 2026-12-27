import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { dataTableColumns } from '@/components/data-table/features';
import { StatusBadge } from '@/components/status-badge';
import { Timestamp } from '@/components/timestamp';
import { ManagedPage } from '@/components/managed/managed-page';
import { ProblemNote } from '@/components/managed/problem-note';
import { CellButton, RowButton } from '@/components/managed/row-button';
import { RuleDialog } from '../components/rule-dialog';
import { RuleRunsDialog } from '../components/rule-runs-dialog';
import { actionsOf, conditionsOf, outcomeLabels } from '../labels';
import { slaQueries } from '../queries/sla.options';
import type { WorkflowRule } from '../schemas/sla.schemas';
import { useManagedList } from '@/components/managed/use-managed-list';
import { formatRelative } from '@/lib/format';

const helper = dataTableColumns<WorkflowRule>();

type Open = (task: 'edit' | 'runs', rule: WorkflowRule) => void;

const columnsFor = (open: Open) =>
  helper.columns([
    helper.accessor('name', {
      header: 'Rule',
      meta: { label: 'Rule' },
      cell: ({ row: { original: rule }, table }) => {
        const isHere = (column: string) => table.options.meta?.crowdedOut.has(column);

        return (
          <>
            <RowButton
              onClick={() => {
                open('edit', rule);
              }}
            >
              {rule.name}
            </RowButton>
            {isHere('conditions') && (
              <span className="block text-xs text-muted-foreground">When {conditionsOf(rule)}</span>
            )}
            {isHere('actions') && (
              <span className="block text-xs text-muted-foreground">{actionsOf(rule)}</span>
            )}
            {rule.problem && <ProblemNote>{rule.problem}</ProblemNote>}
            {(isHere('isActive') || isHere('lastRun')) && (
              <span className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
                {isHere('isActive') && <ActiveBadge isActive={rule.isActive} />}
                {isHere('lastRun') && <RunsButton rule={rule} open={open} />}
              </span>
            )}
          </>
        );
      },
    }),
    helper.accessor('position', {
      header: 'Position',
      meta: { label: 'Position', from: 672, align: 'end' },
      size: 95,
      cell: ({ getValue }) => getValue(),
    }),
    helper.display({
      id: 'conditions',
      header: 'When a ticket is',
      meta: { label: 'When a ticket is', from: 900 },
      size: 230,
      cell: ({ row: { original } }) => conditionsOf(original),
    }),
    helper.display({
      id: 'actions',
      header: 'Do this',
      meta: { label: 'Do this', from: 900 },
      size: 230,
      cell: ({ row: { original } }) => actionsOf(original),
    }),
    helper.accessor('isActive', {
      header: 'Status',
      meta: { label: 'Status', from: 672 },
      size: 100,
      cell: ({ getValue }) => <ActiveBadge isActive={getValue()} />,
    }),
    helper.display({
      id: 'lastRun',
      header: 'Last run',
      meta: { label: 'Last run', from: 672 },
      size: 180,
      cell: ({ row: { original } }) => <RunsButton rule={original} open={open} />,
    }),
    helper.accessor('updatedAt', {
      header: 'Updated',
      meta: { label: 'Updated', from: 1200 },
      size: 130,
      sortDescFirst: true,
      cell: ({ getValue }) => (
        <Timestamp value={getValue()} className="block truncate text-muted-foreground" />
      ),
    }),
  ]);

function ActiveBadge({ isActive }: { isActive: boolean }) {
  return <StatusBadge tone={isActive ? 'success' : 'neutral'}>{isActive ? 'On' : 'Off'}</StatusBadge>;
}

function RunsButton({ rule, open }: { rule: WorkflowRule; open: Open }) {
  if (!rule.lastRun) return <span className="text-muted-foreground">Not run yet</span>;
  const { label } = outcomeLabels[rule.lastRun.outcome];

  return (
    <CellButton
      label={`${label}, ${formatRelative(rule.lastRun.occurredAt)}, runs of ${rule.name}`}
      onClick={() => {
        open('runs', rule);
      }}
    >
      <span className="truncate">
        {label}, <Timestamp value={rule.lastRun.occurredAt} />
      </span>
    </CellButton>
  );
}

export function WorkflowRulesPage() {
  const [list, changeList] = useManagedList(['position', 'name', 'isActive', 'updatedAt']);
  const [task, setTask] = useState<{ kind: 'edit' | 'runs'; rule: WorkflowRule | undefined }>();
  // Made once: with new ones a row would be rebuilt, and lose the focus that a closing dialog returns.
  const [columns] = useState(() =>
    columnsFor((kind, rule) => {
      setTask({ kind, rule });
    }),
  );
  const close = () => {
    setTask(undefined);
  };

  return (
    <ManagedPage
      title="Workflow rules"
      description="What NEXUS does by itself when somebody opens a ticket or changes one."
      creation={{
        label: 'New rule',
        onCreate: () => {
          setTask({ kind: 'edit', rule: undefined });
        },
      }}
      tableId="workflow-rules"
      columns={columns}
      query={useQuery(slaQueries.rules(list))}
      list={list}
      onListChange={changeList}
      emptyTitle="No rule yet"
      emptyText="A rule can hand tickets to a team or a person, or set their priority."
    >
      {task?.kind === 'edit' && <RuleDialog rule={task.rule} onClose={close} />}
      {task?.kind === 'runs' && task.rule && <RuleRunsDialog rule={task.rule} onClose={close} />}
    </ManagedPage>
  );
}
