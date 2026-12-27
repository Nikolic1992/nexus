import { historyEntry, listItem, page } from './ticket-data';

const period = { from: '2027-01-01', to: '2027-01-30', today: '2027-01-30', timeZone: 'Europe/Belgrade' };

export const summary = {
  period,
  created: { current: 31, previous: 12 },
  resolved: { current: 8, previous: 9 },
  averageResolutionMinutes: { current: 3024, previous: null },
  slaCompliance: { current: { met: 42, missed: 8 }, previous: { met: 9, missed: 1 } },
  open: 25,
  unassigned: 7,
  overdue: 2,
  slaBreached: 3,
  calculatedAt: '2027-01-30T09:00:00Z',
};

export const trends = {
  period,
  bucketSize: 'Day',
  points: [
    {
      from: '2027-01-29',
      to: '2027-01-29',
      startsAt: '2027-01-28T23:00:00Z',
      created: 4,
      resolved: 0,
      averageResolutionMinutes: null,
    },
    {
      from: '2027-01-30',
      to: '2027-01-30',
      startsAt: '2027-01-29T23:00:00Z',
      created: 27,
      resolved: 8,
      averageResolutionMinutes: 3024,
    },
  ],
  calculatedAt: '2027-01-30T09:00:00Z',
};

export const breakdowns = {
  period,
  total: 31,
  statuses: [
    { status: 'New', count: 23 },
    { status: 'Resolved', count: 8 },
  ],
  priorities: [{ priority: 'Critical', count: 31 }],
  departments: [{ department: { id: 'dep-it', name: 'IT Support' }, count: 31 }],
  calculatedAt: '2027-01-30T09:00:00Z',
};

export const workload = {
  teams: [
    {
      department: { id: 'dep-it', name: 'IT Support' },
      team: { id: 'team-desk', name: 'Service Desk' },
      open: 9,
      unassigned: 0,
      overdue: 2,
      urgent: 3,
    },
    {
      department: { id: 'dep-it', name: 'IT Support' },
      team: null,
      open: 4,
      unassigned: 4,
      overdue: 0,
      urgent: 0,
    },
  ],
  calculatedAt: '2027-01-30T09:00:00Z',
};

export const performance = {
  period,
  departmentIds: ['dep-it'],
  agentCount: 1,
  agents: [
    {
      agent: { id: 'agent-2', displayName: 'Priya Nair' },
      resolved: 8,
      averageResolutionMinutes: 3024,
      open: 5,
    },
  ],
  calculatedAt: '2027-01-30T09:00:00Z',
};

/** The Overview page as the server answers it, for stubTicketApi. */
export const dashboardRoutes = {
  'GET /dashboard/summary': () => Response.json(summary),
  'GET /dashboard/trends': () => Response.json(trends),
  'GET /dashboard/breakdowns': () => Response.json(breakdowns),
  'GET /dashboard/workload': () => Response.json(workload),
  'GET /dashboard/performance': () => Response.json(performance),
  'GET /dashboard/activity': () =>
    Response.json([
      {
        ...historyEntry(),
        ticket: { id: 'ticket-1', number: 'NEX-000128', subject: 'Laptop does not start' },
      },
    ]),
  'GET /tickets': () => page([listItem()], 11),
};
