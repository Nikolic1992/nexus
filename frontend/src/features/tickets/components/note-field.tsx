import { useQuery } from '@tanstack/react-query';
import { cn } from 'cn';
import { type KeyboardEvent, useId, useRef, useState } from 'react';
import { Avatar } from '@/components/avatar';
import { type FieldProps, useTextField } from '@/components/form/use-field';
import { Textarea } from '@/components/ui/textarea';
import type { Person } from '@/features/directory/schemas/directory.schemas';
import { useDebouncedValue } from '@/lib/use-debounced-value';
import { mentionAt } from '../mentions';
import { ticketQueries } from '../queries/ticket.options';

interface NoteFieldProps extends FieldProps {
  ticketId: string;
  rows: number;
  mentioned: readonly Person[];
  onMention: (person: Person) => void;
}

/** A text area that offers colleagues after an @. The text keeps their name, the form their identifier. */
export function NoteField({ ticketId, rows, mentioned, onMention, ...field }: NoteFieldProps) {
  const { inputProps, frame } = useTextField(field);
  const input = useRef<HTMLTextAreaElement>(null);
  const listId = useId();
  const [cursor, setCursor] = useState<number>();
  const [active, setActive] = useState(0);
  const text = inputProps.value;
  const mention = cursor === undefined ? undefined : mentionAt(text, cursor);
  const isWritten = mentioned.some(({ displayName }) => displayName === mention?.search.trim());
  const isOpen = mention !== undefined && !isWritten;
  const search = useDebouncedValue(mention?.search.trim() ?? '', 200);
  const { data, isPlaceholderData } = useQuery({
    ...ticketQueries.colleagues(ticketId, search),
    enabled: isOpen,
  });
  const people = isOpen ? (data ?? []) : [];

  function choose(person: Person) {
    if (!mention) return;
    const end = mention.start + person.displayName.length + 2;
    inputProps.onChange({
      target: {
        value: `${text.slice(0, mention.start)}@${person.displayName} ${text.slice(cursor)}`,
      },
    });
    onMention(person);
    setCursor(undefined);
    requestAnimationFrame(() => {
      input.current?.setSelectionRange(end, end);
    });
  }

  function onKeyDown(event: KeyboardEvent) {
    if (people.length === 0 || event.ctrlKey || event.metaKey) return;

    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      setActive((active + (event.key === 'ArrowDown' ? 1 : people.length - 1)) % people.length);
    } else if ((event.key === 'Enter' || event.key === 'Tab') && !isPlaceholderData) {
      const person = people[active];
      if (!person) return;
      event.preventDefault();
      choose(person);
    } else if (event.key === 'Escape') {
      event.preventDefault();
      setCursor(undefined);
    }
  }

  return frame(
    <div className="relative">
      <Textarea
        {...inputProps}
        ref={input}
        rows={rows}
        aria-autocomplete="list"
        aria-controls={people.length > 0 ? listId : undefined}
        aria-activedescendant={people[active] ? `${listId}-${active}` : undefined}
        onChange={(event) => {
          inputProps.onChange(event);
          setCursor(event.target.selectionStart);
          setActive(0);
        }}
        onKeyDown={onKeyDown}
        onBlur={() => {
          setCursor(undefined);
          inputProps.onBlur();
        }}
      />
      {people.length > 0 && (
        <div
          id={listId}
          role="listbox"
          aria-label="Colleagues"
          className="absolute top-full left-0 z-20 mt-1 max-h-60 w-full max-w-xs overflow-y-auto rounded-md border bg-popover p-1 shadow-md"
        >
          {people.map((person, index) => (
            <div
              key={person.id}
              id={`${listId}-${index}`}
              role="option"
              tabIndex={-1}
              aria-selected={index === active}
              className={cn(
                'flex cursor-default items-center gap-2 rounded-sm px-2 py-1.5 text-sm',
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
              <Avatar name={person.displayName} />
              <span className="truncate">{person.displayName}</span>
            </div>
          ))}
        </div>
      )}
      <p role="status" className="sr-only">
        {people.length > 0 &&
          `${people.length === 1 ? 'One colleague' : `${people.length} colleagues`}. Use the arrow keys and Enter.`}
      </p>
    </div>,
  );
}
