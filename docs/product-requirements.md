# Product requirements

## Problem

Requests to internal departments arrive by email, chat and in person. Nobody can say what is open, who owns it, or whether it will be done on time. NEXUS gives every department one place to receive, assign, track and measure work.

## Users

| Role | Needs | Sees |
| --- | --- | --- |
| Requester | Ask for help and follow progress | Their own tickets; public replies only |
| Agent | Work a queue quickly, know what is due next | Tickets in the departments whose teams they belong to, and their own |
| Manager | Balance workload, prevent SLA breaches | Everything in their departments, plus reports |
| Admin | Configure departments, teams, SLAs and users | The whole organisation |
| SuperAdmin | Everything above, plus permission management | The whole organisation |

| Permission | Requester | Agent | Manager | Admin | SuperAdmin |
| --- | :-: | :-: | :-: | :-: | :-: |
| `tickets.read`, `.create`, `.reopen` | ✓ | ✓ | ✓ | ✓ | ✓ |
| `tickets.update`, `.assign`, `.close` | | ✓ | ✓ | ✓ | ✓ |
| `reports.read` | | | ✓ | ✓ | ✓ |
| `tickets.delete`, `users.manage`, `departments.manage`, `sla.manage`, `audit.read`, `operations.manage` | | | | ✓ | ✓ |
| `settings.manage` | | | | | ✓ |

These are the starting values. They live in the database and can be changed; seeding again does not undo a change. A permission says what someone may do, and the "Sees" column says to which tickets. `audit.read` works only for roles that see the whole organisation. `operations.manage` covers background work that failed.

Self-registration always creates a Requester. Only an administrator can grant any other role.

## Scope

1. **Tickets**: create, edit, assign, transfer, comment, note, resolve, close, reopen, watch, bulk update, attach files.
2. **Dashboard**: live KPIs, trends and workload for a chosen period.
3. **Tables**: server-side search, filters, sorting, paging, saved views and CSV export.
4. **SLA**: response and resolution targets in business hours, with escalation, and workflow rules that sort new tickets.
5. **Notifications**: in-app, with per-user preferences.
6. **Administration**: users, roles, departments, teams, SLA policies, audit log.

**Not in the first version:** email delivery, a visual workflow editor, multiple organisations, native mobile apps, single sign-on.

## Ticket lifecycle

| From | Allowed next |
| --- | --- |
| New | Open, In Progress, Resolved |
| Open | In Progress, Pending Customer, Pending Internal, Resolved |
| In Progress | Open, Pending Customer, Pending Internal, Resolved |
| Pending Customer, Pending Internal | In Progress, Resolved |
| Resolved | Closed, Reopened |
| Closed | Reopened |
| Reopened | In Progress, Pending Customer, Pending Internal, Resolved |

The domain model enforces this table, and the API returns the allowed next statuses with each ticket. The interface never holds its own copy of the rules. Closing requires `tickets.close`; reopening requires `tickets.reopen`, which requesters have for their own tickets. A closed ticket is read-only until it is reopened.

## Quality targets

Phase 7 measured the times with 100,000 tickets: [Performance](performance.md).

| Area | Target |
| --- | --- |
| Ticket list and detail | Under 200 ms at the 95th percentile, server time |
| Dashboard | Under 500 ms uncached |
| Concurrent edits | Never silently overwritten; the second writer gets a 409 |
| Duplicate submission | A retried create never produces a second ticket |
| Cache outage | All features keep working, more slowly |
| Accessibility | WCAG 2.2 AA; every flow usable by keyboard |
