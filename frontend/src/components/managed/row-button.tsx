import type { ReactNode } from 'react';

/** Opens the editor of a row. It covers the whole row, which stays one stop for the keyboard. */
export function RowButton({ children, onClick }: { children: ReactNode; onClick: () => void }) {
  return (
    <button
      type="button"
      className="block max-w-full truncate text-left font-medium outline-none after:absolute after:inset-0 focus-visible:after:ring-2 focus-visible:after:ring-ring focus-visible:after:ring-inset"
      onClick={onClick}
    >
      {children}
    </button>
  );
}

/** A second action of a row, above the button that covers it. */
export function CellButton({
  label,
  children,
  onClick,
}: {
  label: string;
  children: ReactNode;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      className="relative z-10 -mx-1 inline-flex min-h-7 max-w-full items-center gap-2 rounded-sm px-1 text-left text-primary underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
      onClick={onClick}
    >
      {children}
    </button>
  );
}
