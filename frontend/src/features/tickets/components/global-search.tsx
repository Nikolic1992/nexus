import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { SearchIcon } from 'lucide-react';
import { type KeyboardEvent, useEffect, useId, useState } from 'react';
import { useNavigate } from 'react-router';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { describeError } from '@/lib/api';
import { useDebouncedValue } from '@/lib/use-debounced-value';
import { ticketListPath } from '../list-search';
import { ticketQueries } from '../queries/ticket.options';
import { TicketStatusBadge } from './ticket-badges';

/** Finds a ticket from every page: by its number, or by words from its subject or description. */
export function GlobalSearch() {
  const [isOpen, setIsOpen] = useState(false);

  useEffect(() => {
    function onKeyDown(event: globalThis.KeyboardEvent) {
      if (
        (event.ctrlKey || event.metaKey) &&
        !event.shiftKey &&
        !event.altKey &&
        event.key.toLowerCase() === 'k'
      ) {
        event.preventDefault();
        setIsOpen(true);
      }
    }

    window.addEventListener('keydown', onKeyDown);
    return () => {
      window.removeEventListener('keydown', onKeyDown);
    };
  }, []);

  return (
    <>
      <Button
        variant="outline"
        size="sm"
        aria-label="Search all tickets"
        aria-keyshortcuts="Control+K Meta+K"
        title="Search all tickets (Ctrl+K)"
        className="justify-start font-normal text-muted-foreground max-lg:size-8 max-lg:justify-center max-lg:border-transparent max-lg:p-0 max-lg:shadow-none lg:w-60"
        onClick={() => {
          setIsOpen(true);
        }}
      >
        <SearchIcon aria-hidden />
        <span className="max-lg:hidden">Search all tickets</span>
        <kbd aria-hidden className="ml-auto font-sans text-xs max-lg:hidden">
          Ctrl K
        </kbd>
      </Button>
      <Dialog open={isOpen} onOpenChange={setIsOpen}>
        <DialogContent className="p-0 max-sm:inset-y-0 max-sm:max-h-none max-sm:rounded-none sm:top-[12vh] sm:max-w-xl sm:translate-y-0 sm:p-0">
          <DialogTitle className="sr-only">Search all tickets</DialogTitle>
          <DialogDescription className="sr-only">
            Type words or a ticket number. The arrow keys choose a result, and Enter opens it.
          </DialogDescription>
          <SearchForm
            onDone={() => {
              setIsOpen(false);
            }}
          />
        </DialogContent>
      </Dialog>
    </>
  );
}

function SearchForm({ onDone }: { onDone: () => void }) {
  const navigate = useNavigate();
  const listId = useId();
  const [text, setText] = useState('');
  const [active, setActive] = useState(0);
  const wanted = text.trim();
  const asked = useDebouncedValue(wanted);
  const { data, error, isPlaceholderData } = useQuery(ticketQueries.search(asked));

  // Results of an earlier text stay visible until the new ones arrive, but cannot be chosen: they would
  // open something that nobody asked for.
  const isCurrent = wanted === asked && !isPlaceholderData && data !== undefined;
  const tickets = wanted === '' ? [] : (data?.items ?? []);
  const totalCount = isCurrent ? data.totalCount : 0;
  // The last option leads to the list.
  const optionCount = wanted === '' ? 0 : tickets.length + 1;
  const isOpen = optionCount > 0;

  function go(path: string) {
    onDone();
    void navigate(path);
  }

  function choose(index: number) {
    const ticket = isCurrent ? tickets[index] : undefined;
    go(ticket ? `/tickets/${ticket.id}` : ticketListPath({ search: wanted }));
  }

  function onKeyDown(event: KeyboardEvent) {
    if (!isOpen) return;

    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      setActive((active + (event.key === 'ArrowDown' ? 1 : optionCount - 1)) % optionCount);
    } else if (event.key === 'Enter') {
      event.preventDefault();
      choose(active);
    }
  }

  const option = (index: number) => ({
    id: `${listId}-${index}`,
    role: 'option',
    tabIndex: -1,
    'aria-selected': index === active,
    className: cn(
      'flex cursor-pointer items-center gap-3 rounded-md px-3 py-2 text-sm',
      index === active && 'bg-accent',
    ),
    onMouseMove: () => {
      setActive(index);
    },
    // Keeps the focus in the field, where the keyboard works.
    onMouseDown: (event: { preventDefault: () => void }) => {
      event.preventDefault();
    },
    onClick: () => {
      choose(index);
    },
  });

  return (
    <>
      <div className="flex items-center gap-3 border-b pr-14 pl-4">
        <SearchIcon aria-hidden className="size-4 shrink-0 text-muted-foreground" />
        <input
          type="text"
          role="combobox"
          aria-label="Search all tickets"
          aria-expanded={isOpen}
          aria-controls={listId}
          aria-autocomplete="list"
          aria-activedescendant={isOpen ? `${listId}-${Math.min(active, optionCount - 1)}` : undefined}
          autoComplete="off"
          enterKeyHint="search"
          maxLength={200}
          placeholder="Words or a number, such as NEX-000128"
          className="h-14 w-full min-w-0 bg-transparent text-base outline-none placeholder:text-muted-foreground pointer-coarse:text-[16px]"
          value={text}
          onChange={(event) => {
            setText(event.target.value);
            setActive(0);
          }}
          onKeyDown={onKeyDown}
        />
      </div>
      <div className="p-2">
        <div id={listId} role="listbox" aria-label="Tickets" aria-busy={isOpen && !isCurrent}>
          {isOpen && (
            <>
              {tickets.map((ticket, index) => (
                <div key={ticket.id} {...option(index)}>
                  <span className={cn('min-w-0 flex-1', !isCurrent && 'opacity-60')}>
                    <span className="block truncate font-medium">{ticket.subject}</span>
                    <span className="block truncate text-xs text-muted-foreground">
                      <span className="font-mono">{ticket.number}</span> {ticket.department.name}
                    </span>
                  </span>
                  <TicketStatusBadge status={ticket.status} />
                </div>
              ))}
              <div {...option(tickets.length)}>
                <SearchIcon aria-hidden className="size-4 text-muted-foreground" />
                <span className="min-w-0 truncate">
                  {isCurrent && totalCount > 0
                    ? totalCount === 1
                      ? 'Show it in the list'
                      : `Show all ${totalCount.toLocaleString('en-GB')} in the list`
                    : `Search the list for “${wanted}”`}
                </span>
              </div>
            </>
          )}
        </div>
        <p
          role="status"
          className={isCurrent && totalCount > 0 ? 'sr-only' : 'px-3 py-2 text-sm text-muted-foreground'}
        >
          {wanted === ''
            ? 'Searches subjects, descriptions and numbers of the tickets you can see.'
            : error
              ? `${describeError(error).title}.`
              : !isCurrent
                ? 'Searching…'
                : totalCount === 0
                  ? 'No ticket matches.'
                  : `${totalCount} found.`}
        </p>
      </div>
    </>
  );
}
