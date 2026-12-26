import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { XIcon } from 'lucide-react';
import { type KeyboardEvent, useId, useState } from 'react';
import { useFieldContext } from '@/components/form/form-context';
import { type FieldProps, useFieldFrame } from '@/components/form/use-field';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useDebouncedValue } from '@/lib/use-debounced-value';
import { directoryQueries } from '../queries/directory.options';
import type { Requester } from '../schemas/directory.schemas';

/** Finds a person by name or address. The form field holds the identifier, or nothing. */
export function RequesterField({ label, description }: FieldProps) {
  const field = useFieldContext<string>();
  const { controlProps, frame } = useFieldFrame({ label, description });
  const listId = useId();
  const [selected, setSelected] = useState<Requester | null>(null);
  const [text, setText] = useState('');
  const [isOpen, setIsOpen] = useState(false);
  const [active, setActive] = useState(0);
  const search = useDebouncedValue(text.trim());
  const { data: people = [], isFetching, error } = useQuery(directoryQueries.requesters(search));
  const canSearch = text.trim().length >= 2;

  function choose(person: Requester) {
    setSelected(person);
    setText('');
    setIsOpen(false);
    field.handleChange(person.id);
  }

  function onKeyDown(event: KeyboardEvent) {
    if (!isOpen || people.length === 0) return;

    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      setActive((active + (event.key === 'ArrowDown' ? 1 : people.length - 1)) % people.length);
    } else if (event.key === 'Enter') {
      event.preventDefault();
      const person = people[active];
      if (person) choose(person);
    } else if (event.key === 'Escape') {
      setIsOpen(false);
    }
  }

  if (selected && field.state.value === selected.id) {
    return frame(
      <div className="flex h-9 items-center gap-2 rounded-md border border-input pr-1 pl-3 dark:bg-input/30">
        <span className="min-w-0 flex-1 truncate">
          {selected.displayName} <span className="text-muted-foreground">{selected.email}</span>
        </span>
        <Button
          id={controlProps.id}
          type="button"
          variant="ghost"
          size="icon-xs"
          aria-label={`Remove ${selected.displayName}`}
          onClick={() => {
            setSelected(null);
            field.handleChange('');
          }}
        >
          <XIcon aria-hidden />
        </Button>
      </div>,
    );
  }

  return frame(
    <div className="relative">
      <Input
        {...controlProps}
        role="combobox"
        aria-expanded={isOpen && canSearch}
        aria-controls={listId}
        aria-autocomplete="list"
        aria-activedescendant={isOpen && people[active] ? `${listId}-${active}` : undefined}
        autoComplete="off"
        placeholder="Search by name or email"
        value={text}
        onChange={(event) => {
          setText(event.target.value);
          setActive(0);
          setIsOpen(true);
        }}
        onKeyDown={onKeyDown}
        onBlur={() => {
          setIsOpen(false);
          controlProps.onBlur();
        }}
      />
      {isOpen && canSearch && (
        <div className="absolute inset-x-0 top-full z-20 mt-1 rounded-md border bg-popover p-1 shadow-md">
          <div id={listId} role="listbox" aria-label={label}>
            {people.map((person, index) => (
              <div
                key={person.id}
                id={`${listId}-${index}`}
                role="option"
                tabIndex={-1}
                aria-selected={index === active}
                className={cn(
                  'flex cursor-default flex-wrap items-baseline gap-x-2 rounded-sm px-2 py-1.5 text-sm',
                  index === active && 'bg-accent',
                )}
                // A click would come too late: pressing the button already moves focus and closes the list.
                onMouseDown={(event) => {
                  event.preventDefault();
                  choose(person);
                }}
                onMouseMove={() => {
                  setActive(index);
                }}
              >
                {person.displayName}
                <span className="text-muted-foreground">{person.email}</span>
              </div>
            ))}
          </div>
          {people.length === 0 && (
            <p role="status" className="px-2 py-1.5 text-sm text-muted-foreground">
              {error ? 'The search failed. Try again.' : isFetching ? 'Searching…' : 'Nobody found.'}
            </p>
          )}
        </div>
      )}
    </div>,
  );
}
