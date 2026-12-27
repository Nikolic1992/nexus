import { queueSearch } from '../list-search';
import type { QueueNumberKind } from '../queue-numbers';
import type { TicketQueue } from '../schemas/ticket.schemas';
import { NumberLink } from './number-link';

export function QueueNumber({
  queue,
  number: { key, label, search },
}: {
  queue: TicketQueue;
  number: QueueNumberKind;
}) {
  const name = queue.team?.name ?? `${queue.department.name}, no team`;

  return (
    // Above the link that covers the row.
    <span className="relative z-10">
      <NumberLink
        value={queue[key]}
        label={`${label.toLowerCase()} in ${name}`}
        search={{ ...queueSearch(queue), ...search }}
        className={key === 'overdue' ? 'font-medium text-tone-danger' : undefined}
      />
    </span>
  );
}
