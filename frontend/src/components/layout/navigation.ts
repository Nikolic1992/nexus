import {
  ActivityIcon,
  BookOpenIcon,
  BuildingIcon,
  CalendarClockIcon,
  ChartColumnIcon,
  ContactIcon,
  GaugeIcon,
  InboxIcon,
  LayoutDashboardIcon,
  LayersIcon,
  type LucideIcon,
  RotateCwIcon,
  ScrollTextIcon,
  SettingsIcon,
  ShieldCheckIcon,
  SwatchBookIcon,
  TagIcon,
  TicketIcon,
  UserRoundCogIcon,
  UsersRoundIcon,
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
  { label: 'Requesters', to: '/customers', icon: ContactIcon },
  { label: 'Teams', to: '/teams', icon: UsersRoundIcon },
  { label: 'Departments', to: '/departments', icon: BuildingIcon },
];

const forRequesters: NavigationItem[] = [overview, { label: 'My tickets', to: '/tickets', icon: TicketIcon }];

const knowledge: NavigationItem = { label: 'Knowledge base', to: '/knowledge', icon: BookOpenIcon };

const reports: NavigationItem = { label: 'Reports', to: '/reports', icon: ChartColumnIcon };

/** With the permission that each page needs. The status of the system is for everybody. */
const administration: (NavigationItem & { permission?: string })[] = [
  { label: 'Users', to: '/admin/users', icon: UserRoundCogIcon, permission: 'users.manage' },
  { label: 'Roles', to: '/admin/roles', icon: ShieldCheckIcon, permission: 'users.manage' },
  { label: 'Categories', to: '/admin/categories', icon: TagIcon, permission: 'departments.manage' },
  { label: 'SLA policies', to: '/admin/sla-policies', icon: GaugeIcon, permission: 'sla.manage' },
  { label: 'Business hours', to: '/admin/business-hours', icon: CalendarClockIcon, permission: 'sla.manage' },
  { label: 'Workflow rules', to: '/admin/workflow-rules', icon: WorkflowIcon, permission: 'sla.manage' },
  { label: 'Settings', to: '/admin/settings', icon: SettingsIcon, permission: 'settings.manage' },
  { label: 'Audit log', to: '/admin/audit-log', icon: ScrollTextIcon, permission: 'audit.read' },
  { label: 'Failed work', to: '/admin/failed-work', icon: RotateCwIcon, permission: 'operations.manage' },
  { label: 'System status', to: '/system/status', icon: ActivityIcon },
];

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
    {
      label: 'Support',
      items: [
        ...(permissions.includes('tickets.update') ? forStaff : forRequesters),
        knowledge,
        ...(permissions.includes('reports.read') ? [reports] : []),
      ],
    },
    {
      label: 'Administration',
      items: administration.filter(({ permission }) => !permission || permissions.includes(permission)),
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
