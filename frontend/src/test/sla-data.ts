import type { BusinessHours, RuleRun, SlaPolicy, WorkflowRule } from '@/features/sla/schemas/sla.schemas';
import type { SlaTarget, TicketSla } from '@/features/tickets/schemas/ticket.schemas';
import { agent } from './ticket-data';

const service = { id: 'dep-it', name: 'IT Support' };
const desk = { id: 'team-desk', name: 'Service Desk' };

export const administrator = {
  ...agent,
  roles: ['Administrator'],
  permissions: [...agent.permissions, 'reports.read', 'sla.manage'],
};

const MINUTE = 60_000;

/** A target whose deadline is so many minutes from now, or was. */
export function clock(minutes: number, changes: Partial<TicketSla> = {}): TicketSla {
  return {
    kind: 'Resolution',
    state: minutes > 0 ? 'OnTrack' : 'Breached',
    // Half a minute more, so that the test may take its time.
    dueAt: new Date(Date.now() + (minutes + 0.5) * MINUTE).toISOString(),
    remainingMinutes: null,
    ...changes,
  };
}

export function target(minutes: number, changes: Partial<SlaTarget> = {}): SlaTarget {
  return { ...clock(minutes), isMissed: minutes <= 0, targetMinutes: 240, completedAt: null, ...changes };
}

export const officeHours: BusinessHours = {
  id: 'hours-1',
  name: 'Office',
  timeZone: 'Europe/Belgrade',
  periods: (['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'] as const).map((day) => ({
    day,
    opensAt: '08:00:00',
    closesAt: '17:00:00',
  })),
  holidays: [{ id: 'holiday-1', date: '2027-01-01', name: 'New Year' }],
  policyCount: 1,
  version: 3,
  updatedAt: '2027-01-04T09:00:00Z',
};

export const policy: SlaPolicy = {
  id: 'policy-1',
  name: 'IT service',
  department: service,
  businessHours: { id: 'hours-1', name: 'Office' },
  warningPercent: 80,
  targets: [
    { priority: 'Critical', firstResponseMinutes: 30, resolutionMinutes: 240 },
    { priority: 'Low', firstResponseMinutes: null, resolutionMinutes: 2400 },
  ],
  escalations: [{ kind: 'Resolution', trigger: 'Breached', team: desk, priority: 'High', problem: null }],
  version: 7,
  updatedAt: '2027-01-04T09:00:00Z',
};

export const rule: WorkflowRule = {
  id: 'rule-1',
  name: 'Critical IT',
  isActive: true,
  position: 100,
  department: service,
  category: null,
  priorities: ['Critical'],
  team: desk,
  assignee: null,
  setPriority: null,
  problem: null,
  lastRun: { outcome: 'Applied', occurredAt: '2027-01-04T09:00:00Z' },
  version: 2,
  updatedAt: '2027-01-04T09:00:00Z',
};

export const run: RuleRun = {
  id: 'run-1',
  ticket: { id: 'ticket-1', number: 'NEX-000128', subject: 'Laptop does not start' },
  outcome: 'Applied',
  detail: null,
  occurredAt: '2027-01-04T09:00:00Z',
};
