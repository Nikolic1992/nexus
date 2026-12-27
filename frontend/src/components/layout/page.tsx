import { cn } from 'cn';
import type { ReactNode } from 'react';

interface PageProps {
  title: string;
  /** Tables and workspaces use the whole window; text stays at a readable width. */
  wide?: boolean;
  description?: string;
  actions?: ReactNode;
  children: ReactNode;
}

export function Page({ title, wide = false, description, actions, children }: PageProps) {
  return (
    <div className={cn('mx-auto w-full px-4 py-6 sm:px-6', wide ? 'max-w-[100rem]' : 'max-w-5xl lg:py-8')}>
      <title>{`${title} · NEXUS`}</title>
      <header className="mb-6 flex flex-wrap items-end justify-between gap-x-6 gap-y-3">
        <div className="min-w-0">
          <h1 className="text-2xl font-semibold break-words">{title}</h1>
          {description && <p className="mt-1 max-w-prose text-muted-foreground">{description}</p>}
        </div>
        {actions && <div className="flex items-center gap-2">{actions}</div>}
      </header>
      {children}
    </div>
  );
}
