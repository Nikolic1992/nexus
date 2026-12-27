import { cn } from 'cn';
import { MenuIcon, PanelLeftIcon } from 'lucide-react';
import { type ReactNode, useEffect, useState } from 'react';
import { Outlet } from 'react-router';
import { Button } from '@/components/ui/button';
import { Sheet, SheetContent, SheetDescription, SheetTitle, SheetTrigger } from '@/components/ui/sheet';
import { readPreference, writePreference } from '@/lib/storage';
import { Breadcrumbs } from './breadcrumbs';
import { PageAnnouncer } from './page-announcer';
import { SidebarContent } from './sidebar';
import { ThemeMenu } from './theme-menu';
import { usePageChange } from './use-page-change';

const COLLAPSED_KEY = 'nexus.sidebar-collapsed';

interface AppShellProps {
  /** Decide which destinations the navigation offers. */
  permissions: readonly string[];
  search: ReactNode;
  notifications: ReactNode;
  accountMenu: ReactNode;
}

export function AppShell({ permissions, search, notifications, accountMenu }: AppShellProps) {
  const [collapsed, setCollapsed] = useState(() => readPreference(COLLAPSED_KEY) === 'true');
  const [mobileOpen, setMobileOpen] = useState(false);
  const main = usePageChange();

  useEffect(() => {
    writePreference(COLLAPSED_KEY, String(collapsed));
  }, [collapsed]);

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if ((event.ctrlKey || event.metaKey) && !event.shiftKey && event.key.toLowerCase() === 'b') {
        event.preventDefault();
        setCollapsed((value) => !value);
      }
    }

    window.addEventListener('keydown', onKeyDown);
    return () => {
      window.removeEventListener('keydown', onKeyDown);
    };
  }, []);

  return (
    <div className="flex h-dvh">
      <a
        href="#main"
        className="sr-only z-50 rounded-md bg-primary px-3 py-2 text-sm font-medium text-primary-foreground focus:not-sr-only focus:absolute focus:top-2 focus:left-2"
      >
        Skip to content
      </a>

      <aside
        className={cn(
          'hidden shrink-0 border-r border-sidebar-border transition-[width] duration-150 md:block',
          collapsed ? 'w-14' : 'w-58',
        )}
      >
        <SidebarContent permissions={permissions} collapsed={collapsed} />
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-12 shrink-0 items-center gap-2 border-b px-3">
          <Sheet open={mobileOpen} onOpenChange={setMobileOpen}>
            <SheetTrigger asChild>
              <Button variant="ghost" size="icon-sm" className="md:hidden" aria-label="Open navigation">
                <MenuIcon aria-hidden />
              </Button>
            </SheetTrigger>
            <SheetContent side="left" className="w-64 p-0">
              <SheetTitle className="sr-only">Navigation</SheetTitle>
              <SheetDescription className="sr-only">Go to another part of NEXUS</SheetDescription>
              <SidebarContent
                permissions={permissions}
                onNavigate={() => {
                  setMobileOpen(false);
                }}
              />
            </SheetContent>
          </Sheet>

          <Button
            variant="ghost"
            size="icon-sm"
            className="hidden md:inline-flex"
            aria-label="Collapse sidebar"
            aria-pressed={collapsed}
            aria-keyshortcuts="Control+B Meta+B"
            title="Collapse sidebar (Ctrl+B)"
            onClick={() => {
              setCollapsed((value) => !value);
            }}
          >
            <PanelLeftIcon aria-hidden />
          </Button>

          <Breadcrumbs permissions={permissions} />

          <div className="ml-auto flex shrink-0 items-center gap-1">
            {search}
            {notifications}
            <ThemeMenu />
            {accountMenu}
          </div>
        </header>

        {/* Relative, or text that is only for screen readers would lengthen the page around this area. */}
        <main ref={main} id="main" tabIndex={-1} className="relative flex-1 overflow-y-auto outline-none">
          <Outlet />
        </main>
        <PageAnnouncer />
      </div>
    </div>
  );
}
