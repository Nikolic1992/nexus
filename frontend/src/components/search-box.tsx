import { SearchIcon } from 'lucide-react';
import { useEffect, useRef } from 'react';
import { Input } from '@/components/ui/input';

const PAUSE_MS = 300;

/**
 * Searches once typing pauses. The input keeps its own text, so a slow navigation can never overwrite
 * what is being typed; it follows the address only when that changes for another reason, such as Back.
 */
export function SearchBox({
  value,
  label,
  placeholder,
  maxLength = 100,
  onSearch,
}: {
  value: string;
  label: string;
  placeholder: string;
  /** What the server accepts. */
  maxLength?: number;
  onSearch: (text: string) => void;
}) {
  const input = useRef<HTMLInputElement>(null);
  const sent = useRef(value);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);

  useEffect(() => {
    if (value !== sent.current && input.current) {
      sent.current = value;
      input.current.value = value;
    }
  }, [value]);

  useEffect(
    () => () => {
      clearTimeout(timer.current);
    },
    [],
  );

  function search(text: string, pause: number) {
    clearTimeout(timer.current);
    timer.current = setTimeout(() => {
      if (text === sent.current) return;
      sent.current = text;
      onSearch(text);
    }, pause);
  }

  return (
    <div className="relative w-full sm:w-72">
      <SearchIcon
        aria-hidden
        className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground"
      />
      <Input
        ref={input}
        type="search"
        aria-label={label}
        placeholder={placeholder}
        maxLength={maxLength}
        defaultValue={value}
        className="h-8 pl-8"
        onChange={(event) => {
          search(event.target.value, PAUSE_MS);
        }}
        onKeyDown={(event) => {
          if (event.key === 'Enter') search(event.currentTarget.value, 0);
        }}
      />
    </div>
  );
}
