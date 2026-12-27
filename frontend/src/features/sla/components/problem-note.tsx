import { TriangleAlertIcon } from 'lucide-react';

/** Something here cannot work at present, in the server's words. */
export function ProblemNote({ children }: { children: string }) {
  return (
    <span className="mt-0.5 flex items-start gap-1.5 text-xs text-tone-danger">
      <TriangleAlertIcon aria-hidden className="mt-0.5 size-3 shrink-0" />
      {children}
    </span>
  );
}
