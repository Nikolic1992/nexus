import {
  ActivityIcon,
  CalendarClockIcon,
  GaugeIcon,
  InboxIcon,
  LayoutDashboardIcon,
  LayersIcon,
  type LucideIcon,
  SwatchBookIcon,
  TicketIcon,
  WorkflowIcon,
} from 'lucide-react';

export interface NavigationItem {
  label: string;
  /** With a query when the destination is one view of a page. */
  to: string;
  icon: LucideIcon;
}

export interface NavigationSection {
  label: string;
  items: NavigationItem[];
}

const overview: NavigationItem = { label: 'Overview', to: '/', icon: LayoutDashboardIcon };

const forStaff: NavigationItem[] = [
  overview,
  { label: 'My work', to: '/tickets?view=mine', icon: InboxIcon },
  { label: 'All tickets', to: '/tickets', icon: TicketIcon },
  { label: 'Queues', to: '/queues', icon: LayersIcon },
];

const forRequesters: NavigationItem[] = [overview, { label: 'My tickets', to: '/tickets', icon: TicketIcon }];

const forSlaManagers: NavigationItem[] = [
  { label: 'SLA policies', to: '/admin/sla-policies', icon: GaugeIcon },
  { label: 'Business hours', to: '/admin/business-hours', icon: CalendarClockIcon },
  { label: 'Workflow rules', to: '/admin/workflow-rules', icon: WorkflowIcon },
];

const systemStatus: NavigationItem = { label: 'System status', to: '/system/status', icon: ActivityIcon };

const development: NavigationSection[] = [
  ...(import.meta.env.DEV
    ? [
        {
          label: 'Development',
          items: [{ label: 'Design system', to: '/dev/design-system', icon: SwatchBookIcon }],
        },
      ]
    : []),
];

/** Each destination is added together with its page, so the sidebar never offers a dead end. */
export function navigationFor(permissions: readonly string[]): NavigationSection[] {
  return [
    { label: 'Support', items: permissions.includes('tickets.update') ? forStaff : forRequesters },
    {
      label: 'Administration',
      items: [...(permissions.includes('sla.manage') ? forSlaManagers : []), systemStatus],
    },
    ...development,
  ];
}

/** Where somebody is. A view of a page is more specific than the page, so it wins. */
export function currentItem(
  navigation: readonly NavigationSection[],
  { pathname, search }: { pathname: string; search: string },
): NavigationItem | undefined {
  const items = navigation.flatMap((section) => section.items);
  const view = new URLSearchParams(search).get('view');

  return (
    items.find(({ to }) => view !== null && to === `${pathname}?view=${view}`) ??
    items.find(({ to }) => pathname === to || (to !== '/' && pathname.startsWith(`${to}/`)))
  );
}
