import { cn } from 'cn';
import { ChevronRightIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Link, useLocation, useMatches } from 'react-router';
import { currentItem, navigationFor } from './navigation';

/** What a page below a navigation item sets as its route's handle, to name itself in the trail. */
export interface RouteHandle {
  crumb: ReactNode;
}

export function Breadcrumbs({ permissions }: { permissions: readonly string[] }) {
  const navigation = navigationFor(permissions);
  const item = currentItem(navigation, useLocation());
  const handle = useMatches().at(-1)?.handle;
  const section = navigation.find(({ items }) => items.some((other) => other === item));

  const crumb = hasCrumb(handle) ? handle.crumb : undefined;

  // Pages that the navigation does not lead to, such as the account, stand by themselves.
  if (!section || !item) {
    return crumb === undefined ? null : (
      <nav aria-label="Breadcrumb" className="min-w-0">
        <ol className="text-sm">
          <Current>{crumb}</Current>
        </ol>
      </nav>
    );
  }

  return (
    <nav aria-label="Breadcrumb" className="min-w-0">
      <ol className="flex items-center gap-1.5 text-sm">
        <li className="hidden text-muted-foreground sm:block">{section.label}</li>
        <Separator className="hidden sm:block" />
        {crumb === undefined ? (
          <Current>{item.label}</Current>
        ) : (
          <>
            <li className="min-w-0 truncate text-muted-foreground">
              <Link
                to={item.to}
                className="rounded-sm outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
              >
                {item.label}
              </Link>
            </li>
            <Separator />
            <Current className="shrink-0">{crumb}</Current>
          </>
        )}
      </ol>
    </nav>
  );
}

function hasCrumb(handle: unknown): handle is RouteHandle {
  return typeof handle === 'object' && handle !== null && 'crumb' in handle;
}

function Current({ className, children }: { className?: string; children: ReactNode }) {
  return (
    <li aria-current="page" className={cn('truncate font-medium', className)}>
      {children}
    </li>
  );
}

function Separator({ className }: { className?: string }) {
  return (
    <li aria-hidden className={className}>
      <ChevronRightIcon className="size-3.5 text-muted-foreground" />
    </li>
  );
}
