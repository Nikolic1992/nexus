import { cva, type VariantProps } from 'class-variance-authority';
import { cn } from 'cn';
import type { ComponentProps } from 'react';

const badgeVariants = cva(
  'inline-flex h-5.5 w-fit shrink-0 items-center gap-1.5 rounded-full px-2 text-xs font-medium whitespace-nowrap',
  {
    variants: {
      tone: {
        neutral: 'bg-tone-neutral-surface text-tone-neutral [--dot:var(--tone-neutral-solid)]',
        info: 'bg-tone-info-surface text-tone-info [--dot:var(--tone-info-solid)]',
        progress: 'bg-tone-progress-surface text-tone-progress [--dot:var(--tone-progress-solid)]',
        success: 'bg-tone-success-surface text-tone-success [--dot:var(--tone-success-solid)]',
        warning: 'bg-tone-warning-surface text-tone-warning [--dot:var(--tone-warning-solid)]',
        danger: 'bg-tone-danger-surface text-tone-danger [--dot:var(--tone-danger-solid)]',
      },
    },
    defaultVariants: { tone: 'neutral' },
  },
);

export type Tone = NonNullable<VariantProps<typeof badgeVariants>['tone']>;

/** Always carries a text label: the colour supports the meaning and never replaces it. */
export function StatusBadge({
  tone,
  className,
  children,
  ...props
}: ComponentProps<'span'> & { tone: Tone }) {
  return (
    <span className={cn(badgeVariants({ tone }), className)} {...props}>
      <span aria-hidden className="size-1.5 rounded-full bg-(--dot)" />
      {children}
    </span>
  );
}
