import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { SlidersHorizontalIcon, XIcon } from 'lucide-react';
import { useState } from 'react';
import { FilterChip } from '@/components/filter-chip';
import { FilterMenu, type FilterOption } from '@/components/filter-menu';
import { SearchBox } from '@/components/search-box';
import { StatusBadge } from '@/components/status-badge';
import { Button } from '@/components/ui/button';
import { useCurrentUser } from '@/features/auth/current-user';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { formatDays } from '@/lib/format';
import { hasFilters, type ListFilter, type ListSearch, toApiQuery } from '../list-search';
import { ticketQueries } from '../queries/ticket.options';
import { slaStates, ticketPriorities, ticketStatuses } from '../schemas/ticket.schemas';
import { slaStateLabels } from '../sla';
import { useListSearch } from '../use-list-search';
import { PriorityMark, TicketStatusBadge } from './ticket-badges';

const statusOptions = ticketStatuses.map((status) => ({
  value: status,
  label: <TicketStatusBadge status={status} />,
}));
const priorityOptions = ticketPriorities.map((priority) => ({
  value: priority,
  label: <PriorityMark priority={priority} />,
}));
const slaOptions = slaStates.map((state) => ({
  value: state,
  label: <StatusBadge tone={slaStateLabels[state].tone}>{slaStateLabels[state].label}</StatusBadge>,
}));

interface TicketFiltersProps {
  search: ListSearch;
  onChange: (changes: Partial<ListSearch>, options?: { replace: boolean }) => void;
}

export function TicketFilters({ search, onChange }: TicketFiltersProps) {
  const { permissions } = useCurrentUser();
  const isStaff = permissions.includes('tickets.update');
  const mayAssign = permissions.includes('tickets.assign');
  const [isExpanded, setIsExpanded] = useState(false);
  const { data: departments = [] } = useQuery(directoryQueries.departments());
  const { data: teams = [] } = useQuery({ ...directoryQueries.teams(), enabled: isStaff });
  const { data: categories = [] } = useQuery({ ...directoryQueries.categories(), enabled: isStaff });
  const { data: tags = [] } = useQuery({ ...directoryQueries.tags(), enabled: isStaff });
  const { data: assignees = [] } = useQuery({ ...directoryQueries.assignees(), enabled: mayAssign });

  const inDepartment = ({ id, departmentId, name }: { id: string; departmentId: string; name: string }) => ({
    value: id,
    label: (
      <span>
        {name}{' '}
        <span className="text-muted-foreground">
          {departments.find((department) => department.id === departmentId)?.name}
        </span>
      </span>
    ),
  });

  const menu = (filter: ListFilter, label: string, options: readonly FilterOption[]) => (
    <FilterMenu
      label={label}
      options={options}
      selected={search[filter]}
      onChange={(selected) => {
        onChange({ [filter]: selected });
      }}
    />
  );

  return (
    <div className="flex flex-wrap items-center gap-2">
      <SearchBox
        value={search.search}
        label="Search tickets"
        placeholder="Search words or NEX-000128"
        maxLength={200}
        onSearch={(text) => {
          onChange({ search: text }, { replace: true });
        }}
      />
      <Button
        variant="outline"
        size="sm"
        className="font-normal lg:hidden"
        aria-expanded={isExpanded}
        onClick={() => {
          setIsExpanded((value) => !value);
        }}
      >
        <SlidersHorizontalIcon aria-hidden />
        Filters
      </Button>
      <div
        role="group"
        aria-label="Filters"
        className={cn(
          'w-full flex-wrap items-center gap-2 lg:flex lg:w-auto',
          isExpanded ? 'flex' : 'hidden',
        )}
      >
        {menu('status', 'Status', statusOptions)}
        {menu('priority', 'Priority', priorityOptions)}
        {menu(
          'departmentId',
          'Department',
          departments.map(({ id, name }) => ({ value: id, label: name })),
        )}
        {isStaff && menu('teamId', 'Team', [{ value: 'none', label: 'No team' }, ...teams.map(inDepartment)])}
        {mayAssign &&
          search.view !== 'mine' &&
          search.view !== 'unassigned' &&
          menu('assignee', 'Assignee', [
            { value: 'none', label: 'Nobody' },
            ...assignees.map(({ id, displayName }) => ({ value: id, label: displayName })),
          ])}
        {isStaff && menu('categoryId', 'Category', categories.map(inDepartment))}
        {isStaff &&
          menu(
            'tag',
            'Tag',
            tags.map((tag) => ({ value: tag, label: tag })),
          )}
        {(isStaff || search.sla.length > 0) && menu('sla', 'SLA', slaOptions)}
        <Button
          variant="outline"
          size="sm"
          title="Past the due date that somebody entered"
          aria-pressed={search.overdue}
          className="font-normal aria-pressed:border-primary/50 aria-pressed:bg-accent"
          onClick={() => {
            // A ticket cannot be both.
            onChange({ overdue: !search.overdue, dueSoon: false });
          }}
        >
          Overdue
        </Button>
        <Button
          variant="outline"
          size="sm"
          aria-pressed={search.dueSoon}
          title="Due within the next seven days"
          className="font-normal aria-pressed:border-primary/50 aria-pressed:bg-accent"
          onClick={() => {
            onChange({ dueSoon: !search.dueSoon, overdue: false });
          }}
        >
          Due soon
        </Button>
      </div>
      <DayFilter
        label="Created"
        from={search.createdFrom}
        to={search.createdTo}
        onRemove={() => {
          onChange({ createdFrom: '', createdTo: '' });
        }}
      />
      <DayFilter
        label="Resolved"
        from={search.resolvedFrom}
        to={search.resolvedTo}
        onRemove={() => {
          onChange({ resolvedFrom: '', resolvedTo: '' });
        }}
      />
      {search.requester && (
        <RequesterFilter
          id={search.requester}
          onRemove={() => {
            onChange({ requester: '' });
          }}
        />
      )}
      {hasFilters(search) && (
        <Button
          variant="ghost"
          size="sm"
          onClick={() => {
            onChange({
              saved: '',
              search: '',
              overdue: false,
              dueSoon: false,
              createdFrom: '',
              createdTo: '',
              resolvedFrom: '',
              resolvedTo: '',
              requester: '',
              status: [],
              priority: [],
              departmentId: [],
              teamId: [],
              assignee: [],
              categoryId: [],
              tag: [],
              sla: [],
            });
          }}
        >
          <XIcon aria-hidden />
          Clear filters
        </Button>
      )}
    </div>
  );
}

/** Set by links from the dashboard. Shown even on a phone, or a short list would have no visible reason. */
function DayFilter({
  label,
  from,
  to,
  onRemove,
}: {
  label: string;
  from: string;
  to: string;
  onRemove: () => void;
}) {
  if (!from && !to) return null;

  const days =
    from && to ? formatDays(from, to) : from ? `from ${formatDays(from)}` : `until ${formatDays(to)}`;

  return <FilterChip text={`${label} ${days}`} onRemove={onRemove} />;
}

/** Set by links from the list of requesters. Their name is on the tickets, when there are any. */
function RequesterFilter({ id, onRemove }: { id: string; onRemove: () => void }) {
  const [search] = useListSearch();
  const { data } = useQuery(ticketQueries.list(toApiQuery(search)));
  const name = data?.items.find(({ requester }) => requester.id === id)?.requester.displayName;

  return <FilterChip text={name ? `Requested by ${name}` : 'Requested by one person'} onRemove={onRemove} />;
}
