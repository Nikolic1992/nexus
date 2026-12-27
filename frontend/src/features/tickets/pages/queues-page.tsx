import { useQuery } from '@tanstack/react-query';
import { ColumnMenu } from '@/components/data-table/column-menu';
import { DataTable } from '@/components/data-table/data-table';
import { useDataTable } from '@/components/data-table/use-data-table';
import { Page } from '@/components/layout/page';
import { queueColumns } from '../components/queue-columns';
import { ticketQueries } from '../queries/ticket.options';
import type { TicketQueue } from '../schemas/ticket.schemas';

export function QueuesPage() {
  const query = useQuery(ticketQueries.queues());
  const model = useDataTable({ id: 'queues', columns: queueColumns, rows: query.data ?? noQueues, getRowId });

  return (
    <Page
      title="Queues"
      wide
      description="Open tickets of each team. A ticket that no team has yet waits at the top of its department."
      actions={<ColumnMenu model={model} />}
    >
      <DataTable
        model={model}
        label="Queues"
        query={query}
        loadingLabel="Loading queues"
        empty={
          <>
            <h2 className="font-medium">You have no queues</h2>
            <p className="mx-auto mt-1 max-w-md text-muted-foreground">
              They belong to the departments whose teams you are in. An administrator can add you to a team.
            </p>
          </>
        }
      />
    </Page>
  );
}

const noQueues: readonly TicketQueue[] = [];

function getRowId({ department, team }: TicketQueue) {
  return team?.id ?? department.id;
}
