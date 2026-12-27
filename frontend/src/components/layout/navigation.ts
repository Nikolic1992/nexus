import {
  ActivityIcon,
  InboxIcon,
  LayoutDashboardIcon,
  LayersIcon,
  type LucideIcon,
  SwatchBookIcon,
  TicketIcon,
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

const others: NavigationSection[] = [
  {
    label: 'Administration',
    items: [{ label: 'System status', to: '/system/status', icon: ActivityIcon }],
  },
  ...(import.meta.env.DEV
    ? [
        {
          label: 'Development',
          items: [{ label: 'Design system', to: '/dev/design-system', icon: SwatchBookIcon }],
        },
      ]
    : []),
];

const staffNavigation: NavigationSection[] = [{ label: 'Support', items: forStaff }, ...others];
const requesterNavigation: NavigationSection[] = [{ label: 'Support', items: forRequesters }, ...others];

/** Each destination is added together with its page, so the sidebar never offers a dead end. */
export function navigationFor(permissions: readonly string[]): NavigationSection[] {
  return permissions.includes('tickets.update') ? staffNavigation : requesterNavigation;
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
