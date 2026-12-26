import { ChevronRightIcon } from 'lucide-react';
import { useLocation } from 'react-router';
import { navigation } from './navigation';

export function Breadcrumbs() {
  const { pathname } = useLocation();
  const section = navigation.find(({ items }) => items.some((item) => item.to === pathname));
  const item = section?.items.find(({ to }) => to === pathname);

  if (!section || !item) return null;

  return (
    <nav aria-label="Breadcrumb" className="min-w-0">
      <ol className="flex items-center gap-1.5 text-sm">
        <li className="hidden text-muted-foreground sm:block">{section.label}</li>
        <li aria-hidden className="hidden text-muted-foreground sm:block">
          <ChevronRightIcon className="size-3.5" />
        </li>
        <li aria-current="page" className="truncate font-medium">
          {item.label}
        </li>
      </ol>
    </nav>
  );
}
