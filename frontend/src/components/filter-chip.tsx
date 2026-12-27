import { XIcon } from 'lucide-react';

/** A filter that a link has set. Always in view, or a short list would have no visible reason. */
export function FilterChip({ text, onRemove }: { text: string; onRemove: () => void }) {
  return (
    <span className="inline-flex h-8 items-center gap-1 rounded-md border border-primary/50 bg-accent pl-3 text-sm">
      {text}
      <button
        type="button"
        aria-label={`Remove filter: ${text}`}
        className="grid size-7 place-items-center rounded-md text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
        onClick={onRemove}
      >
        <XIcon aria-hidden className="size-3.5" />
      </button>
    </span>
  );
}
