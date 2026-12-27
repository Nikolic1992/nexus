import { cn } from 'cn';
import { Link } from 'react-router';
import type { ListSearch } from '@/features/tickets/list-search';
import { ticketListPath } from '@/features/tickets/list-search';

interface NumberLinkProps {
  value: number;
  /** What the number counts, for whoever hears the link without its row: "overdue in Service Desk". */
  label: string;
  /** The tickets behind the number, or nothing when no filter finds them. */
  search?: Partial<ListSearch>;
  className?: string;
}

/** Leads from a number to the tickets it counts. */
export function NumberLink({ value, label, search, className }: NumberLinkProps) {
  if (value === 0) return <span className="text-muted-foreground">0</span>;
  const text = value.toLocaleString('en-GB');
  if (!search) return <span className={className}>{text}</span>;

  return (
    <Link
      to={ticketListPath(search)}
      aria-label={`${text} ${label}`}
      className={cn(
        'rounded-sm underline decoration-muted-foreground/40 underline-offset-4 outline-none hover:decoration-current focus-visible:ring-2 focus-visible:ring-ring',
        className,
      )}
    >
      {text}
    </Link>
  );
}
