# 0007. Team membership decides which departments someone works in

**Status:** accepted and implemented, December 2026.

## Context

The requirements let agents see "tickets in the departments they belong to". The original data model stores teams and team members but nothing that links a user to a department.

## Decision

Someone works in a department when they are a member of an active team in it. There is no separate membership table.

| Role | Sees |
| --- | --- |
| Admin, SuperAdmin | Every ticket of the organisation |
| Agent, Manager | Tickets of the departments they work in, and tickets they requested |
| Requester | Tickets they requested. Being listed in a team by mistake changes nothing |

**What someone may do depends on the ticket's department as well as the permission.** An IT agent who asks HR for something is an ordinary requester there: they see their ticket, but not its internal notes, and cannot assign, edit or resolve it.

| Situation | Answer |
| --- | --- |
| The role lacks the permission | 403, for every ticket alike |
| The ticket is not visible | 404, as if it did not exist |
| The ticket is visible, but another department handles it | 403 `auth.forbidden` |

`TicketViewer` holds these facts for a request, and `VisibleTo(viewer)` applies them in the query. Both are in `Features/Tickets/TicketAccess.cs`.

## Why

A second table would hold the same facts twice, and the two would drift apart. Teams are how departments already organise people.

## Consequences

- A department without teams has no agents. The seeder therefore gives each new department at least one.
- An agent cannot belong to a department without choosing a team. If that is ever needed, a general team solves it.
- Membership is read for each request, so removing someone from a team takes effect at once. Their open tickets go back to the team ([ADR 0011](0011-administration.md)).
