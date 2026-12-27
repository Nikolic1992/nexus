import { cn } from 'cn';
import { ZapIcon } from 'lucide-react';
import { Avatar } from '@/components/avatar';
import type { Person } from '@/features/directory/schemas/directory.schemas';

/** Without a person it was NEXUS itself: a rule, an escalation or a deadline. */
export function ActorAvatar({ actor, className }: { actor: Person | null; className?: string }) {
  if (actor) return <Avatar name={actor.displayName} className={className} />;

  return (
    <span
      aria-hidden
      className={cn(
        'grid size-6 shrink-0 place-items-center rounded-full bg-tone-progress-surface text-tone-progress',
        className,
      )}
    >
      <ZapIcon className="size-3.5" />
    </span>
  );
}
