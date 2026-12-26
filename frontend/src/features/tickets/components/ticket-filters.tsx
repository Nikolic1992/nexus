import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { SlidersHorizontalIcon, XIcon } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { useCurrentUser } from '@/features/auth/current-user';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { hasFilters, type ListFilter, type ListSearch } from '../list-search';
import { ticketPriorities, ticketStatuses } from '../schemas/ticket.schemas';
import { FilterMenu, type FilterOption } from './filter-menu';
import { SearchBox } from './search-box';
import { PriorityMark, TicketStatusBadge } from './ticket-badges';

const statusOptions = ticketStatuses.map((status) => ({
  value: status,
  label: <TicketStatusBadge status={status} />,
}));
const priorityOptions = ticketPriorities.map((priority) => ({
  value: priority,
  label: <PriorityMark priority={priority} />,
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
        {isStaff && menu('teamId', 'Team', teams.map(inDepartment))}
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
        <Button
          variant="outline"
          size="sm"
          aria-pressed={search.overdue}
          className="font-normal aria-pressed:border-primary/50 aria-pressed:bg-accent"
          onClick={() => {
            onChange({ overdue: !search.overdue });
          }}
        >
          Overdue
        </Button>
      </div>
      {hasFilters(search) && (
        <Button
          variant="ghost"
          size="sm"
          onClick={() => {
            onChange({
              search: '',
              overdue: false,
              status: [],
              priority: [],
              departmentId: [],
              teamId: [],
              assignee: [],
              categoryId: [],
              tag: [],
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
