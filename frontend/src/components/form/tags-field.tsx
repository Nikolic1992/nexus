import { XIcon } from 'lucide-react';
import { type KeyboardEvent, useId, useState } from 'react';
import { useFieldContext } from './form-context';
import { type FieldProps, useFieldFrame } from './use-field';

/** Enter or a comma adds what was typed. Leaving the field adds it as well, so nothing gets lost. */
export function TagsField({
  label,
  description,
  suggestions = [],
}: FieldProps & { suggestions?: readonly string[] }) {
  const field = useFieldContext<string[]>();
  const { controlProps, frame } = useFieldFrame({ label, description });
  const [draft, setDraft] = useState('');
  const listId = useId();
  const tags = field.state.value;

  function add(text: string) {
    const added = text
      .split(',')
      .map((tag) => tag.trim().toLowerCase())
      .filter((tag) => tag && !tags.includes(tag));
    if (added.length > 0) field.handleChange([...tags, ...new Set(added)]);
    setDraft('');
  }

  function onKeyDown(event: KeyboardEvent) {
    if (event.key === 'Enter' && draft.trim()) {
      event.preventDefault();
      add(draft);
    } else if (event.key === 'Backspace' && draft === '' && tags.length > 0) {
      field.handleChange(tags.slice(0, -1));
    }
  }

  return frame(
    <div className="flex min-h-9 flex-wrap items-center gap-1.5 rounded-md border border-input px-2 py-1 shadow-xs transition-[color,box-shadow] focus-within:border-ring focus-within:ring-[3px] focus-within:ring-ring/50 has-aria-invalid:border-destructive dark:bg-input/30">
      {tags.map((tag) => (
        <span
          key={tag}
          className="inline-flex items-center gap-0.5 rounded-sm bg-secondary pl-2 text-sm text-secondary-foreground"
        >
          {tag}
          <button
            type="button"
            aria-label={`Remove tag ${tag}`}
            className="grid size-6 place-items-center rounded-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
            onClick={() => {
              field.handleChange(tags.filter((other) => other !== tag));
            }}
          >
            <XIcon aria-hidden className="size-3" />
          </button>
        </span>
      ))}
      <input
        {...controlProps}
        value={draft}
        list={listId}
        autoComplete="off"
        className="h-6 min-w-24 flex-1 bg-transparent text-base outline-none pointer-coarse:text-[16px] [&::-webkit-calendar-picker-indicator]:hidden!"
        onChange={(event) => {
          if (event.target.value.includes(',')) add(event.target.value);
          else setDraft(event.target.value);
        }}
        onKeyDown={onKeyDown}
        onBlur={() => {
          if (draft.trim()) add(draft);
          controlProps.onBlur();
        }}
      />
      <datalist id={listId}>
        {suggestions
          .filter((tag) => !tags.includes(tag))
          .map((tag) => (
            <option key={tag} value={tag} />
          ))}
      </datalist>
    </div>,
  );
}
