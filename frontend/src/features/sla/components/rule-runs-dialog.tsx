import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { DataTable } from '@/components/data-table/data-table';
import { dataTableColumns } from '@/components/data-table/features';
import { Pagination } from '@/components/data-table/pagination';
import { useDataTable } from '@/components/data-table/use-data-table';
import { StatusBadge } from '@/components/status-badge';
import { Timestamp } from '@/components/timestamp';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { outcomeLabels } from '../labels';
import { slaQueries } from '../queries/sla.options';
import type { RuleRun, WorkflowRule } from '../schemas/sla.schemas';

const helper = dataTableColumns<RuleRun>();
const columns = helper.columns([
  helper.accessor('ticket', {
    header: 'Ticket',
    meta: { label: 'Ticket' },
    cell: ({ row: { original }, table }) => (
      <>
        {original.ticket ? (
          <Link
            to={`/tickets/${original.ticket.id}`}
            className="block truncate font-medium underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset"
          >
            {original.ticket.subject}
          </Link>
        ) : (
          <span className="block text-muted-foreground">A ticket you cannot see</span>
        )}
        {original.ticket && (
          <span className="font-mono text-xs text-muted-foreground">{original.ticket.number}</span>
        )}
        {original.detail && <span className="block text-xs text-tone-danger">{original.detail}</span>}
        {table.options.meta?.crowdedOut.has('outcome') && (
          <span className="mt-1.5 flex items-center gap-2 text-xs text-muted-foreground">
            <Outcome run={original} />
            <Timestamp value={original.occurredAt} />
          </span>
        )}
      </>
    ),
  }),
  helper.accessor('outcome', {
    header: 'Result',
    meta: { label: 'Result', from: 540 },
    size: 160,
    cell: ({ row: { original } }) => <Outcome run={original} />,
  }),
  helper.accessor('occurredAt', {
    header: 'When',
    meta: { label: 'When', from: 540 },
    size: 130,
    cell: ({ getValue }) => <Timestamp value={getValue()} className="block truncate text-muted-foreground" />,
  }),
]);

/** What a rule did, newest first, with the reason when it could not do it. */
export function RuleRunsDialog({ rule, onClose }: { rule: WorkflowRule; onClose: () => void }) {
  const [{ page, pageSize }, setPage] = useState({ page: 1, pageSize: 10 });
  const query = useQuery(slaQueries.ruleRuns(rule.id, page, pageSize));
  const model = useDataTable({
    id: 'rule-runs',
    columns,
    rows: query.data?.items ?? noRuns,
    getRowId,
    compactBelow: 0,
  });

  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-3xl">
        <DialogTitle>Runs of “{rule.name}”</DialogTitle>
        <DialogDescription>
          Every ticket that began to match its conditions while it was switched on.
        </DialogDescription>
        <div className="mt-5">
          <DataTable
            model={model}
            label={`Runs of ${rule.name}`}
            query={query}
            loadingLabel="Loading runs"
            empty={<p className="text-muted-foreground">It has not run yet.</p>}
            pagination={
              query.data && (
                <Pagination
                  page={query.data.page}
                  pageSize={query.data.pageSize}
                  totalCount={query.data.totalCount}
                  onPageChange={(next) => {
                    setPage({ page: next, pageSize });
                  }}
                  onPageSizeChange={(size) => {
                    setPage({ page: 1, pageSize: size });
                  }}
                />
              )
            }
          />
        </div>
      </DialogContent>
    </Dialog>
  );
}

function Outcome({ run }: { run: RuleRun }) {
  const { label, tone } = outcomeLabels[run.outcome];
  return <StatusBadge tone={tone}>{label}</StatusBadge>;
}

const noRuns: readonly RuleRun[] = [];

function getRowId({ id }: RuleRun) {
  return id;
}
