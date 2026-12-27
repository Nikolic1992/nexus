import type {
  ManagedCategory,
  ManagedDepartment,
  ManagedTeam,
  ManagedUser,
  Role,
  TeamMember,
} from '@/features/administration/schemas/administration.schemas';
import type { CurrentUser } from '@/features/auth/schemas/auth.schemas';
import type { Notification } from '@/features/notifications/schemas/notification.schemas';
import { agent } from './ticket-data';

const service = { id: '0197f3a0-0000-7000-8000-00000000d001', name: 'IT Support' };

export const manager: CurrentUser = {
  ...agent,
  roles: ['Manager'],
  permissions: [...agent.permissions, 'tickets.reopen', 'reports.read', 'sla.manage'],
};

export const superAdmin: CurrentUser = {
  ...manager,
  roles: ['SuperAdmin'],
  permissions: [
    ...manager.permissions,
    'tickets.delete',
    'users.manage',
    'departments.manage',
    'settings.manage',
    'audit.read',
    'operations.manage',
  ],
};

export const colleague: ManagedUser = {
  id: '0197f3a0-0000-7000-8000-00000000a001',
  version: 5,
  displayName: 'Priya Nair',
  email: 'priya@nexus.example',
  roles: ['Agent'],
  isActive: true,
  teams: [{ id: 'team-desk', name: 'Service Desk', department: 'IT Support' }],
  createdAt: '2027-01-04T08:00:00Z',
  mayChange: true,
};

type RoleAnswer = Omit<Role, 'id'>;

const role = (name: Role['name'], changes: Partial<RoleAnswer>): RoleAnswer => ({
  name,
  reach: 'Departments',
  permissions: ['tickets.read', 'tickets.create', 'tickets.update'],
  allowed: ['tickets.read', 'tickets.create', 'tickets.update', 'tickets.delete'],
  people: 12,
  version: 3,
  mayGrant: true,
  mayChange: true,
  ...changes,
});

export const roles: RoleAnswer[] = [
  role('SuperAdmin', {
    reach: 'Organization',
    permissions: superAdmin.permissions,
    allowed: superAdmin.permissions,
    people: 1,
    mayChange: false,
  }),
  role('Admin', { reach: 'Organization', mayGrant: false, mayChange: false }),
  role('Manager', {}),
  role('Agent', {}),
  role('Requester', {
    reach: 'Own',
    permissions: ['tickets.read', 'tickets.create'],
    allowed: ['tickets.read', 'tickets.create'],
    people: 240,
  }),
];

export const department: ManagedDepartment = {
  id: service.id,
  version: 2,
  key: 'IT',
  name: service.name,
  description: 'Computers and accounts.',
  isActive: true,
  teams: 2,
  people: 9,
  openTickets: 31,
  updatedAt: '2027-01-04T08:00:00Z',
};

export const team: ManagedTeam = {
  id: '0197f3a0-0000-7000-8000-00000000e001',
  version: 4,
  name: 'Service Desk',
  department: service,
  isActive: true,
  members: 6,
  openTickets: 14,
  updatedAt: '2027-01-04T08:00:00Z',
};

export const category: ManagedCategory = {
  id: '0197f3a0-0000-7000-8000-00000000c001',
  version: 1,
  name: 'Hardware',
  department: service,
  isActive: true,
  openTickets: 3,
  updatedAt: '2027-01-04T08:00:00Z',
};

export const member: TeamMember = {
  id: colleague.id,
  displayName: colleague.displayName,
  email: colleague.email,
  role: 'Agent',
  isActive: true,
  countsAsStaff: true,
};

export function notification(changes: Partial<Notification> = {}): Notification {
  return {
    id: 'news-1',
    kind: 'Commented',
    ticket: { id: 'ticket-1', number: 'NEX-000128', subject: 'Laptop does not start' },
    actor: { id: 'req-1', displayName: 'Hannah Fischer' },
    changes: [],
    isRead: false,
    createdAt: '2027-01-04T09:30:00.123456Z',
    ...changes,
  };
}
