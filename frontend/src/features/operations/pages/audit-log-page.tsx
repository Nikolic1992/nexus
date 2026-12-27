import { useQuery } from '@tanstack/react-query';
import { ExternalLinkIcon } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router';
import { dataTableColumns } from '@/components/data-table/features';
import { FilterChip } from '@/components/filter-chip';
import { FilterMenu } from '@/components/filter-menu';
import { ManagedPage } from '@/components/managed/managed-page';
import { CellButton } from '@/components/managed/row-button';
import { only, useManagedList } from '@/components/managed/use-managed-list';
import { Input } from '@/components/ui/input';
import { actorName } from '@/features/tickets/activity-text';
import { ActorAvatar } from '@/features/tickets/components/actor';
import { isDay } from '@/features/tickets/list-search';
import { formatDateTime } from '@/lib/format';
import { isIdentifier } from '@/lib/identifier';
import { entityLabels, fieldLabel, headlineOf, valueText } from '../audit-text';
import { operationsQueries } from '../queries/operations.options';
import type { AuditEntry } from '../schemas/operations.schemas';

/** What the API calls the actor of everything that NEXUS did by itself. */
const NEXUS = 'none';

const helper = dataTableColumns<AuditEntry>();

function useAuditLogList() {
  return useManagedList([], {
    entityType: (value) => value in entityLabels,
    entity: isIdentifier,
    actor: (value) => value === NEXUS || isIdentifier(value),
    from: isDay,
    to: isDay,
  });
}

/** Leaves only what one person did, or what happened to one thing. */
function NarrowButton({ filter, value, name }: { filter: 'actor' | 'entity'; value: string; name: string }) {
  const [, changeList] = useAuditLogList();

  return (
    <CellButton
      label={filter === 'actor' ? `Show only what ${name} did` : `Show only ${name}`}
      onClick={() => {
        changeList({}, { [filter]: [value] });
      }}
    >
      <span className="truncate">{name}</span>
    </CellButton>
  );
}

const columns = helper.columns([
  helper.accessor('action', {
    header: 'What happened',
    meta: { label: 'What happened' },
    cell: ({ row: { original: entry }, table }) => (
      <div className="flex items-start gap-2.5">
        <ActorAvatar actor={entry.actor} className="mt-0.5" />
        <div className="min-w-0 flex-1">
          <p className="flex flex-wrap items-center gap-x-1.5">
            <NarrowButton filter="actor" value={entry.actor?.id ?? NEXUS} name={actorName(entry.actor)} />
            {headlineOf(entry)}
            {entry.entityName && (
              <NarrowButton filter="entity" value={entry.entityId} name={entry.entityName} />
            )}
            {entry.entityType === 'Ticket' && (
              <Link
                to={`/tickets/${entry.entityId}`}
                aria-label={`Open ${entry.entityName ?? 'the ticket'}`}
                className="grid size-7 place-items-center rounded-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
              >
                <ExternalLinkIcon aria-hidden className="size-3.5" />
              </Link>
            )}
          </p>
          {entry.changes.map((change, index) => (
            <Change key={index} change={change} />
          ))}
          {table.options.meta?.crowdedOut.has('occurredAt') && (
            <span className="block text-xs text-muted-foreground">{formatDateTime(entry.occurredAt)}</span>
          )}
        </div>
      </div>
    ),
  }),
  helper.accessor('occurredAt', {
    header: 'When',
    meta: { label: 'When', from: 672 },
    size: 170,
    cell: ({ getValue }) => (
      <time dateTime={getValue()} className="text-muted-foreground tabular-nums">
        {formatDateTime(getValue())}
      </time>
    ),
  }),
]);

function Change({ change: { field, from, to } }: { change: AuditEntry['changes'][number] }) {
  // Of long texts the log keeps only that they were changed.
  if (from === null && to === null) {
    return <p className="text-xs text-muted-foreground">{fieldLabel(field)}: changed</p>;
  }

  return (
    <p className="line-clamp-3 text-xs break-words text-muted-foreground">
      {fieldLabel(field)}: {from !== null && <s>{valueText(field, from)}</s>}{' '}
      {from !== null && to !== null && '→ '}
      {to === null ? 'removed' : <span className="text-foreground">{valueText(field, to)}</span>}
    </p>
  );
}

export function AuditLogPage() {
  const [list, changeList, filters] = useAuditLogList();
  const [actor, entity] = [filters.actor[0], filters.entity[0]];
  const query = useQuery(
    operationsQueries.auditLog({
      page: list.page,
      pageSize: list.pageSize,
      entityType: filters.entityType,
      entityId: entity,
      actor,
      from: filters.from[0],
      to: filters.to[0],
    }),
  );
  const items = query.data?.items ?? [];
  const actorEntry = items.find((entry) => (entry.actor?.id ?? NEXUS) === actor);
  const entityEntry = items.find(({ entityId }) => entityId === entity);

  return (
    <ManagedPage
      title="Audit log"
      description="Who did what, newest first. What happens to a ticket appears here after a few seconds. Nobody can change or remove an entry."
      tableId="audit-log"
      columns={columns}
      query={query}
      list={list}
      onListChange={changeList}
      isFiltered={Object.values(filters).some((values) => values.length > 0)}
      toolbar={
        <>
          <FilterMenu
            label="About"
            options={Object.entries(entityLabels).map(([value, label]) => ({ value, label }))}
            selected={filters.entityType}
            onChange={(entityType) => {
              changeList({}, { entityType });
            }}
          />
          <DayInput
            label="From"
            value={filters.from[0]}
            onChange={(from) => {
              changeList({}, { from: only(from) });
            }}
          />
          <DayInput
            label="Until"
            value={filters.to[0]}
            onChange={(to) => {
              changeList({}, { to: only(to) });
            }}
          />
          {actor && (
            <FilterChip
              text={`By ${actor === NEXUS ? 'NEXUS' : (actorEntry?.actor?.displayName ?? 'one person')}`}
              onRemove={() => {
                changeList({}, { actor: [] });
              }}
            />
          )}
          {entity && (
            <FilterChip
              text={`Only ${entityEntry?.entityName ?? 'one record'}`}
              onRemove={() => {
                changeList({}, { entity: [] });
              }}
            />
          )}
        </>
      }
      emptyTitle="Nothing has happened yet"
      emptyText="Changes to tickets, people and settings are written down here."
    />
  );
}

function DayInput({
  label,
  value = '',
  onChange,
}: {
  label: string;
  value: string | undefined;
  onChange: (value: string) => void;
}) {
  // While a year is being typed the input holds days such as 0002-01-31, which are nobody's wish yet.
  const [text, setText] = useState(value);
  const [known, setKnown] = useState(value);

  if (value !== known) {
    setKnown(value);
    setText(value);
  }

  return (
    <label className="flex items-center gap-2 text-sm text-muted-foreground">
      {label}
      <Input
        type="date"
        value={text}
        className="h-8 w-38 text-foreground"
        onChange={(event) => {
          const day = event.target.value;
          setText(day);
          if (day === '' || isDay(day)) onChange(day);
        }}
      />
    </label>
  );
}
