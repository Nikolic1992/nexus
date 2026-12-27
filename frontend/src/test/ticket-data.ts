import type { CurrentUser } from '@/features/auth/schemas/auth.schemas';
import type {
  HistoryEntry,
  TicketComment,
  TicketDetail,
  TicketListItem,
} from '@/features/tickets/schemas/ticket.schemas';
import { signedIn, stubFetch, testUser } from './render-app';

const service = { id: 'dep-it', name: 'IT Support' };
const finance = { id: 'dep-fin', name: 'Finance' };

const AGENT_ID = '0197f3a0-0000-7000-8000-000000000002';

export const agent: CurrentUser = {
  ...testUser,
  id: AGENT_ID,
  displayName: 'Tomas Novak',
  roles: ['Agent'],
  permissions: [
    'tickets.read',
    'tickets.create',
    'tickets.update',
    'tickets.assign',
    'tickets.close',
    'knowledge.manage',
  ],
};

export const ticket: TicketDetail = {
  id: 'ticket-1',
  number: 'NEX-000128',
  subject: 'Laptop does not start',
  description: 'Black screen since this morning.',
  status: 'Open',
  priority: 'High',
  department: service,
  team: null,
  category: null,
  requester: { id: 'req-1', displayName: 'Hannah Fischer', email: 'hannah@nexus.example' },
  assignee: null,
  dueAt: null,
  sla: null,
  createdAt: '2027-01-04T08:00:00Z',
  updatedAt: '2027-01-04T09:00:00Z',
  resolvedAt: null,
  closedAt: null,
  version: 4,
  tags: ['laptop'],
  relatedTickets: [],
  attachments: [],
  isWatching: false,
  allowedStatuses: ['InProgress', 'Resolved'],
  abilities: { edit: true, assign: true, reply: true, writeNotes: true, delete: false },
};

/** The same ticket as the server describes it to the person who asked. */
export const asRequester: Partial<TicketDetail> = {
  allowedStatuses: [],
  abilities: { edit: false, assign: false, reply: true, writeNotes: false, delete: false },
};

export function listItem(changes: Partial<TicketListItem> = {}): TicketListItem {
  return { ...ticket, requester: { id: 'req-1', displayName: 'Hannah Fischer' }, sla: null, ...changes };
}

export function comment(changes: Partial<TicketComment> = {}): TicketComment {
  return {
    id: 'comment-1',
    author: { id: AGENT_ID, displayName: 'Tomas Novak' },
    body: 'Please hold the power button for ten seconds.',
    isInternal: false,
    createdAt: '2027-01-04T08:30:00Z',
    ...changes,
  };
}

export function historyEntry(changes: Partial<HistoryEntry> = {}): HistoryEntry {
  return {
    id: 'entry-1',
    actor: { id: AGENT_ID, displayName: 'Tomas Novak' },
    action: 'StatusChanged',
    isInternal: false,
    changes: [{ field: 'status', from: 'New', to: 'PendingCustomer' }],
    occurredAt: '2027-01-04T08:20:00Z',
    ...changes,
  };
}

export function page(items: unknown[], totalCount = items.length) {
  return Response.json({ items, page: 1, pageSize: 25, totalCount });
}

const reference: Record<string, unknown> = {
  '/saved-views': [],
  '/notifications/unread-count': { count: 0, isMore: false },
  '/departments': [
    { ...service, key: 'IT', description: 'Computers and accounts.', worksHere: true },
    { ...finance, key: 'FIN', description: null, worksHere: false },
  ],
  '/teams': [
    { id: 'team-desk', departmentId: 'dep-it', name: 'Service Desk' },
    { id: 'team-pay', departmentId: 'dep-fin', name: 'Payables' },
  ],
  '/categories': [
    { id: 'cat-hw', departmentId: 'dep-it', name: 'Hardware' },
    { id: 'cat-inv', departmentId: 'dep-fin', name: 'Invoices' },
  ],
  '/tags': ['laptop', 'vpn'],
  '/articles/suggestions': [],
  '/assignees': [
    { id: AGENT_ID, displayName: 'Tomas Novak' },
    { id: 'agent-2', displayName: 'Priya Nair' },
  ],
};

export interface Call {
  method: string;
  path: string;
  query: URLSearchParams;
  body: unknown;
  headers: Headers;
}

/**
 * Answers like the ticket API. The routes are "METHOD /path" without the version prefix; anything that a
 * test does not mention is reference data, or fails the request loudly.
 */
export function stubTicketApi(
  routes: Record<string, (call: Call) => Response | Promise<Response>>,
  user: CurrentUser = agent,
) {
  const calls: Call[] = [];

  stubFetch(
    signedIn((address, init) => {
      const url = new URL(address, 'http://localhost');
      const call: Call = {
        method: init.method ?? 'GET',
        path: url.pathname.replace('/api/v1', ''),
        query: url.searchParams,
        body: typeof init.body === 'string' ? (JSON.parse(init.body) as unknown) : init.body,
        headers: new Headers(init.headers),
      };
      calls.push(call);

      const answer = routes[`${call.method} ${call.path}`];
      if (answer) return answer(call);
      if (call.method === 'GET' && call.path in reference) return Response.json(reference[call.path]);
      if (call.path.endsWith('/comments') || call.path.endsWith('/history')) return page([]);
      throw new Error(`No answer for ${call.method} ${call.path}`);
    }, user),
  );

  return {
    calls,
    to: (route: string) => calls.filter(({ method, path }) => `${method} ${path}` === route),
  };
}
