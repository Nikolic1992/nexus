import { cn } from 'cn';
import { Link, useLocation } from 'react-router';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';
import { LogoMark } from './logo';
import { currentItem, navigationFor, type NavigationItem } from './navigation';

interface SidebarContentProps {
  permissions: readonly string[];
  collapsed?: boolean;
  onNavigate?: () => void;
}

export function SidebarContent({ permissions, collapsed = false, onNavigate }: SidebarContentProps) {
  const navigation = navigationFor(permissions);
  const current = currentItem(navigation, useLocation());

  return (
    <div className="flex h-full flex-col bg-sidebar text-sidebar-foreground">
      <div className="flex h-12 shrink-0 items-center gap-2.5 px-3.5">
        <LogoMark className="size-7 shrink-0" />
        <span
          className={cn(
            'font-semibold tracking-[0.08em] text-sidebar-accent-foreground',
            collapsed && 'sr-only',
          )}
        >
          NEXUS
        </span>
      </div>

      <nav aria-label="Main" className="flex-1 space-y-5 overflow-y-auto px-2.5 py-3">
        {navigation.map((section) => (
          <div key={section.label}>
            <h2 className={cn('mb-1 px-2 text-xs font-medium text-muted-foreground', collapsed && 'sr-only')}>
              {section.label}
            </h2>
            <ul className="space-y-0.5">
              {section.items.map((item) => (
                <li key={item.to}>
                  <SidebarLink
                    item={item}
                    isCurrent={item === current}
                    collapsed={collapsed}
                    onNavigate={onNavigate}
                  />
                </li>
              ))}
            </ul>
          </div>
        ))}
      </nav>
    </div>
  );
}

interface SidebarLinkProps extends Pick<SidebarContentProps, 'collapsed' | 'onNavigate'> {
  item: NavigationItem;
  isCurrent: boolean;
}

function SidebarLink({ item, isCurrent, collapsed, onNavigate }: SidebarLinkProps) {
  const link = (
    <Link
      to={item.to}
      aria-current={isCurrent ? 'page' : undefined}
      onClick={onNavigate}
      className="flex h-8 items-center gap-2.5 rounded-md px-2 text-sm font-medium outline-none hover:bg-sidebar-accent/60 focus-visible:ring-2 focus-visible:ring-ring aria-[current=page]:bg-sidebar-accent aria-[current=page]:text-sidebar-accent-foreground aria-[current=page]:[&_svg]:text-primary"
    >
      <item.icon aria-hidden className="size-4 shrink-0" />
      <span className={cn('truncate', collapsed && 'sr-only')}>{item.label}</span>
    </Link>
  );

  if (!collapsed) return link;

  return (
    <Tooltip>
      <TooltipTrigger asChild>{link}</TooltipTrigger>
      <TooltipContent side="right" sideOffset={6}>
        {item.label}
      </TooltipContent>
    </Tooltip>
  );
}
