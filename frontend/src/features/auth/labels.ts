const roleLabels: Record<string, string> = { SuperAdmin: 'Super admin' };

const permissionLabels: Record<string, string> = {
  'tickets.read': 'View tickets',
  'tickets.create': 'Create tickets',
  'tickets.update': 'Edit tickets',
  'tickets.assign': 'Assign tickets',
  'tickets.delete': 'Delete tickets',
  'tickets.close': 'Close tickets',
  'tickets.reopen': 'Reopen tickets',
  'knowledge.manage': 'Write and publish help articles',
  'reports.read': 'View reports',
  'users.manage': 'Manage users',
  'departments.manage': 'Manage departments and teams',
  'sla.manage': 'Manage SLA policies',
  'settings.manage': 'Change system settings',
  'audit.read': 'Read the audit log',
  'operations.manage': 'See and retry failed background work',
};

export function roleLabel(role: string): string {
  return roleLabels[role] ?? role;
}

export function permissionLabel(permission: string): string {
  return permissionLabels[permission] ?? permission;
}
