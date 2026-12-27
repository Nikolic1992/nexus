import { ActivityIcon, LayoutDashboardIcon, type LucideIcon, SwatchBookIcon, TicketIcon } from 'lucide-react';

export interface NavigationItem {
  label: string;
  to: string;
  icon: LucideIcon;
}

export interface NavigationSection {
  label: string;
  items: NavigationItem[];
}

/** Each destination is added together with its page, so the sidebar never offers a dead end. */
export const navigation: NavigationSection[] = [
  {
    label: 'Support',
    items: [
      { label: 'Overview', to: '/', icon: LayoutDashboardIcon },
      { label: 'Tickets', to: '/tickets', icon: TicketIcon },
    ],
  },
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
