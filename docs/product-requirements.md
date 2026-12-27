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
| `knowledge.manage` | | ✓ | ✓ | ✓ | ✓ |
| `reports.read` | | | ✓ | ✓ | ✓ |
| `tickets.delete`, `users.manage`, `departments.manage`, `sla.manage`, `audit.read`, `operations.manage` | | | | ✓ | ✓ |
| `settings.manage` | | | | | ✓ |

These are the starting values. They live in the database, and whoever has `settings.manage` can change them on the Roles page; seeding again does not undo a change. SuperAdmin always has all of them. A permission says what someone may do, and the "Sees" column says to which tickets and articles. `audit.read` works only for roles that see the whole organisation. `operations.manage` covers background work that failed.

Self-registration always creates a Requester. Only an administrator can grant any other role.

### Administering access

- Nobody gives a role or permission that goes beyond their own, changes somebody who has more access than they do, or changes their own access.
- The last active SuperAdmin cannot be deactivated or given another role.
- A change takes effect with the next request. Deactivating somebody ends their sessions at once and gives their open tickets back to the team.
- A department or team with open tickets cannot be deactivated. Every open ticket stays visible to somebody who can work on it.
- Administrators do not create accounts or set passwords. People register themselves.

[ADR 0011](adr/0011-administration.md) has the details.

## Notifications

People hear about tickets assigned to them, changed priorities, replies, internal notes that mention them, approaching and missed SLA deadlines, and resolved tickets. Everybody can switch off each kind, and nobody hears about their own actions or about a ticket or note that they may not see. Requesters hear about priorities, public replies and resolutions of their own tickets. [ADR 0010](adr/0010-notifications.md) lists who hears about what.

## Knowledge base

Help articles answer common questions, so that a ticket is not needed. Everybody who is signed in reads what is published.

- With `knowledge.manage`, people write, publish and delete articles of the departments they work in. Articles for the whole organisation are written by Admins and SuperAdmins. Moving an article needs the right to both departments.
- A draft exists only for those who can change it. Nobody else finds it in a list, a search, a suggestion, a number or by its address.
- Articles are written in a small part of Markdown. HTML and scripts in them are shown as text.
- While somebody writes the subject of a ticket, matching articles are suggested. That never gets in the way of sending the ticket.

[ADR 0012](adr/0012-knowledge-base.md) has the details.

## Scope

1. **Tickets**: create, edit, assign, transfer, comment, note, resolve, close, reopen, watch, bulk update, attach files.
2. **Dashboard**: live KPIs, trends and workload for a chosen period.
3. **Tables**: server-side search, filters, sorting, paging, saved views and CSV export.
4. **SLA**: response and resolution targets in business hours, with escalation, and workflow rules that sort new tickets.
5. **Notifications**: in-app, with per-user preferences.
6. **Administration**: users, roles, departments, teams, categories, SLA policies, settings, audit log.
7. **Reports**: the work of departments, teams, categories and agents over a period.
8. **Knowledge base**: help articles with drafts, search and suggestions for new tickets.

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

The times were measured with 100,000 tickets: [Performance](performance.md).

| Area | Target |
| --- | --- |
| Lists and ticket detail | Under 200 ms at the 95th percentile, server time |
| Dashboard and reports | Under 500 ms uncached |
| Concurrent edits | Never silently overwritten; the second writer gets a 409 |
| Duplicate submission | A retried create never produces a second ticket |
| Cache outage | All features keep working, more slowly |
| Accessibility | WCAG 2.2 AA; every flow usable by keyboard |
