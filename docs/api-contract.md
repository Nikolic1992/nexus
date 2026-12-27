# API contract

Base path `/api/v1`. The generated document at `/openapi/v1.json` is authoritative for what exists. This page records the conventions and the plan.

## Conventions

- JSON with camelCase names. Enums are strings, and a number in their place is refused. Dates are ISO 8601 in UTC, and numbers are never quoted.
- Errors are RFC 9457 problem details, with `code` for programs and `traceId` for support:

```json
{
  "title": "The record was changed by someone else",
  "status": 409,
  "detail": "Reload the latest version and apply your changes again.",
  "instance": "/api/v1/tickets/0197…",
  "code": "concurrency.conflict",
  "traceId": "f1bb63def9c074bd59d2a554ca07153a"
}
```

- Lists accept `page` (from 1), `pageSize` (up to 100), `search`, `sort=-createdAt,priority` and repeated filters such as `status=Open&status=New`. An unknown sort field, filter or query parameter returns 400.
- Lists return `{ "items": [], "page": 1, "pageSize": 25, "totalCount": 0 }`.
- An update includes the `version` it was based on. A mismatch returns 409.
- Creating tickets and comments accepts `Idempotency-Key`, and a bulk change requires it. A repeat returns the original response. The same key with a different body returns 422.
- A resource the caller may not see returns 404. The history of a ticket says that another one was linked, and leaves out its number if the caller may not see that ticket.
- Every answer has `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, a content security policy that allows nothing, and `Cache-Control: no-store`. Swagger, which exists in Development only, does without the last two.

| Status | Used for |
| --- | --- |
| 200, 201 with `Location`, 204 | Success |
| 400 | Request failed validation |
| 401, 403 | Not signed in; signed in but lacking the permission |
| 404 | Missing or not visible |
| 409, 422 | Concurrent change; business rule violated |
| 429 | Rate limit, with `Retry-After` |
| 503 | `server.busy`, with `Retry-After`: a policy is being recalculated. Nothing was saved. Repeat the same request, with the same `Idempotency-Key` |

## Endpoints

| Phase | Endpoint | Permission |
| --- | --- | --- |
| **1, live** | `GET /system/status` | Anonymous |
| **2, live** | `POST /auth/register`, `/login`, `/refresh`, `/logout` | Anonymous |
| **2, live** | `GET`, `PATCH /auth/me`; `POST /auth/change-password`, `/logout-everywhere` | Signed in |
| **3, live** | `GET /tickets`, `GET /tickets/{id}` | `tickets.read` |
| **3, live** | `POST /tickets` | `tickets.create` |
| **3, live** | `PATCH /tickets/{id}` | `tickets.update` |
| **3, live** | `POST /tickets/{id}/assign` | `tickets.assign` |
| **3, live** | `POST /tickets/{id}/status` | `tickets.update`, `.close` or `.reopen`, by target |
| **3, live** | `DELETE /tickets/{id}?version=` | `tickets.delete` |
| **3, live** | `GET`, `POST /tickets/{id}/comments`; `GET /tickets/{id}/history` | `tickets.read` |
| **3, live** | `PUT`, `DELETE /tickets/{id}/watch` | `tickets.read` |
| **3, live** | `POST /tickets/{id}/related`, `DELETE /tickets/{id}/related/{relatedId}` | `tickets.update` |
| **3, live** | `POST /tickets/{id}/attachments`, `GET /attachments/{id}` | `tickets.read` |
| **3, live** | `GET /departments`, `/teams`, `/categories` | Signed in |
| **3, live** | `GET /tags` | `tickets.read` |
| **3, live** | `GET /assignees?departmentId=&teamId=` | `tickets.assign` |
| **3, live** | `GET /requesters?search=` | `tickets.update` |
| **4, live** | `GET /dashboard/summary`, `/trends`, `/breakdowns`, `/workload`, `/activity` | `tickets.read`, scoped |
| **4, live** | `GET /dashboard/performance` | `tickets.read` and `reports.read`, scoped |
| **5, live** | `POST /tickets/bulk` | As for the same change to one ticket |
| **5, live** | `GET`, `POST /tickets/export` (streamed CSV) | `tickets.read` |
| **5, live** | `GET /queues` | `tickets.read`, scoped |
| **5, live** | `GET`, `POST /saved-views`; `PUT`, `DELETE /saved-views/{id}` | `tickets.read`, own views |
| **6, live** | `GET`, `POST /sla/policies`; `GET`, `PUT`, `DELETE /sla/policies/{id}` | `sla.manage` |
| **6, live** | `GET`, `POST /sla/business-hours`; `GET`, `PUT`, `DELETE /sla/business-hours/{id}` | `sla.manage` |
| **6, live** | `POST /sla/business-hours/{id}/holidays`, `DELETE …/holidays/{holidayId}` | `sla.manage` |
| **6, live** | `GET`, `POST /workflow-rules`; `GET`, `PUT`, `DELETE /workflow-rules/{id}` | `sla.manage` |
| **6, live** | `GET /workflow-rules/{id}/executions` | `sla.manage` |
| **7, live** | `GET /admin/audit-log` | `audit.read`, and a role that sees the whole organisation |
| **7, live** | `GET /admin/failed-work`, `POST /admin/failed-work/retry` | `operations.manage` |
| **8, live** | `GET /notifications`, `/notifications/unread-count` | Signed in, own |
| **8, live** | `POST /notifications/{id}/read`, `/notifications/read-all` | Signed in, own |
| **8, live** | `GET`, `PUT /notifications/preferences` | Signed in, own |
| **8, live** | `GET /tickets/{id}/colleagues?search=` | `tickets.read`, and working in the department |
| **8, live** | `GET /customers` | `tickets.update`, own departments |
| **8, live** | `GET /departments/overview`, `/departments/{id}`; `GET /teams/overview`, `/teams/{id}`, `/teams/{id}/members` | `tickets.update`, own departments |
| **8, live** | `POST /departments`, `PUT /departments/{id}`; the same for `/teams` | `departments.manage` |
| **8, live** | `PUT`, `DELETE /teams/{id}/members/{userId}` | `departments.manage` |
| **8, live** | `GET /categories/overview`, `/categories/{id}`; `POST /categories`, `PUT /categories/{id}` | `departments.manage` |
| **8, live** | `GET /users`, `GET`, `PUT /users/{id}` | `users.manage` |
| **8, live** | `GET …/{id}/impact` for users, departments, teams, team members and categories | As for changing them |
| **8, live** | `GET /roles` | `users.manage` |
| **8, live** | `PUT /roles/{name}` | `settings.manage` |
| **8, live** | `GET`, `PUT /admin/settings` | `settings.manage` |
| **8, live** | `GET /reports/service`, `/reports/agents`, `/reports/trends` | `reports.read`, scoped |
| **8b, live** | `GET /articles`, `/articles/{id}`, `/articles/suggestions?subject=`, `/articles/abilities` | Signed in |
| **8b, live** | `POST /articles`; `PUT`, `DELETE /articles/{id}` | `knowledge.manage`, own departments |

`users.manage`, `departments.manage` and `settings.manage` also need a role that sees the whole organisation.

### Authentication

`register`, `login`, `refresh` and `change-password` return the same body and set the refresh cookie:

```json
{
  "accessToken": "eyJ…",
  "accessTokenExpiresAt": "2027-01-04T09:10:00Z",
  "user": {
    "id": "0197…",
    "email": "ana@nexus.example",
    "displayName": "Ana Marković",
    "roles": ["Requester"],
    "permissions": ["tickets.create", "tickets.read", "tickets.reopen"]
  }
}
```

Send the access token as `Authorization: Bearer …`. The refresh token never appears in a body.

| `code` | Status | Meaning |
| --- | --- | --- |
| `auth.invalid_credentials` | 401 | Sign-in refused, for whatever reason |
| `auth.session_ended` | 401 | The refresh cookie is missing, expired, revoked or replayed |
| `auth.unauthenticated` | 401 | The access token is missing or no longer valid. Refresh, then repeat |
| `auth.forbidden` | 403 | The permission is missing, or the request came from another site |
| `request.rate_limited` | 429 | Wait for `Retry-After` seconds |

### Rate limits

| What | Limit |
| --- | --- |
| Sign-in, registration and other password attempts | 30 a minute for each network address |
| New tickets, replies and notes together | 60 a minute for each person |
| Uploads | 30 a minute for each person |
| Exports | 2 at a time for each person |
| Bulk changes | 2 at a time for each person |

Each API instance counts for itself. The first three can be configured.

### Tickets

Assignment and status have their own endpoints because each has its own permission, rules and history entry. `PATCH /tickets/{id}` covers subject, description, priority, category, due date and tags. A field that is left out stays as it is; `null` clears the category or the due date.

A permission alone is not enough to work on a ticket: the caller must also work in its department ([ADR 0007](adr/0007-department-membership.md)). Every ticket comes with `allowedStatuses` and `abilities`, so clients never repeat these rules.

| Topic | Rule |
| --- | --- |
| List filters | `status`, `priority`, `departmentId`, `teamId`, `categoryId`, `tag`, `assignee` and `sla` (`Breached`, `AtRisk`, `OnTrack`, `Paused`) can be repeated. `requester`, `watching=true`, `overdue=true`, `dueSoon=true` (the next seven days) and the days below cannot. `assignee` accepts `me` and `none`, `teamId` accepts `none`, `requester` accepts `me` or an identifier |
| Days | `createdFrom`, `createdTo`, `resolvedFrom` and `resolvedTo` take days such as `2027-01-31`, first and last included, in the organisation's time zone |
| Sort fields | `number`, `subject`, `status`, `priority`, `department`, `requester`, `assignee`, `dueAt`, `slaDueAt`, `createdAt`, `updatedAt` |
| `search` | Every word must begin a word of the subject or description. A ticket number such as `NEX-000128` finds that ticket, and puts it first unless `sort` says otherwise |
| Create | `requesterId`, `teamId`, `assigneeId`, `dueAt` and `tags` return 400 unless the caller works in the department. `departments[].worksHere` says where that is |
| Assign | Also transfers between teams and departments. Send the complete placement: a missing team or assignee is cleared. A new department clears the category. The answer is 204 when the caller can no longer see the ticket |
| Closed tickets | Read-only until reopened: 422 `ticket.closed` |
| Comments | `isInternal: true` writes a note that only people working in the department can read. Comments do not change `version`, and notes do not change `updatedAt`, which a requester could notice. A note can name up to 20 colleagues in `mentions`, by identifier. One who cannot read notes on this ticket gives 400. `GET /tickets/{id}/colleagues` finds those who can |
| History | Entries about notes, their files, related tickets, deadlines, rules and escalations are left out for people who may not see them. `actor` is null for what NEXUS did by itself |
| `sla` | In a list, the target to look at first. In a ticket, both targets. Null for people who do not work in the ticket's department, whom the filter and the sort order tell nothing either |
| Attachments | `multipart/form-data` with `file`, and either `commentId` for a file on your own message or `isInternal=true` for an internal one. Limits and formats are in [ADR 0008](adr/0008-attachment-storage.md) |

| `code` | Status | Meaning |
| --- | --- | --- |
| `resource.not_found` | 404 | Missing, or not visible to the caller |
| `concurrency.conflict` | 409 | The `version` is out of date |
| `idempotency.in_progress` | 409 | The first request with this key is still running. Repeat shortly |
| `idempotency.key_reused` | 422 | The key belongs to a different request |
| `ticket.invalid_transition` | 422 | The lifecycle does not allow this status next |
| `ticket.closed` | 422 | Reopen the ticket first |
| `ticket.related_to_itself` | 422 | A ticket cannot be linked to itself |
| `ticket.placement_gone` | 422 | The department, team or person was deactivated at this moment |
| `bulk.too_many_tickets` | 422 | More than 500 tickets match the filter. Nothing was changed |

### SLA and workflow rules

A list item has `"sla": { "state": "AtRisk", "kind": "Resolution", "dueAt": "…", "remainingMinutes": null }`. In a ticket, `sla` is a list of targets, which also have `targetMinutes`, `completedAt` and `isMissed`, and a `state` of null once they are completed. `remainingMinutes` is the working time left while the clock is paused; there is no `dueAt` then. [How the SLA is measured](dashboard-metrics.md#how-the-sla-is-measured) defines the rest.

| Topic | Rule |
| --- | --- |
| Policy | `name`, `departmentId` (null for all departments without their own), `businessHoursId`, `warningPercent` from 1 to 99, `targets` for each priority in minutes of working time, and up to 10 `escalations`. An escalation has `kind`, `trigger` (`Approaching` or `Breached`), and a `teamId`, a `priority` or both. It only ever raises a priority |
| Business hours | `periods` such as `{ "day": "Monday", "opensAt": "22:00:00", "closesAt": "06:00:00" }`. One that ends before it begins ends on the next day, and 00:00 to 00:00 is a whole day. Up to 28 periods and 400 holidays |
| Workflow rule | Conditions `departmentId`, `categoryId`, `priorities`; actions `teamId`, `assigneeId`, `setPriority`. At least one of each. Rules run by `position`, so the last one has the last word. A rule never moves a ticket to another department |
| Changes | `PUT` replaces everything and needs `version`; `DELETE` takes `?version=`. Adding or removing a holiday raises the version of its business hours |
| `problem` | Why a rule or an escalation cannot work at present, for example because its team was deactivated. Otherwise null |
| Executions | What a rule did, newest first: `Applied`, `Unchanged` or `Failed` with `detail`. `ticket` is null when the caller cannot see it |

`business_hours.in_use` (422) means that a policy still uses the hours that were to be deleted.

### Bulk changes

`POST /tickets/bulk` takes either `tickets` or `filter`, and one of `status`, `priority` and `placement`:

```json
{ "tickets": [{ "id": "0197…", "version": 3 }], "priority": "High" }
{ "filter": { "status": ["New"], "teamId": ["none"] }, "placement": { "departmentId": "0197…", "teamId": null, "assigneeId": null } }
```

- `filter` takes the filters of `GET /tickets` and stands for what matches when the request arrives. An empty filter is every ticket the caller can see.
- Every ticket has its own permission check, version check, history and transaction. One that is refused does not stop the others, so the answer is 200:

```json
{
  "total": 3, "changed": 1, "unchanged": 1,
  "failures": [
    { "id": "0197…", "number": "NEX-000128", "subject": "Laptop will not start", "code": "concurrency.conflict", "reason": "Someone else changed it in the meantime, so it was left as it is." }
  ]
}
```

- `code` is what the same change to that one ticket would have been refused with. `number` and `subject` are null for a ticket the caller cannot see.
- A role that can never make the change gets 403 for the whole request.
- Repeating a request with its `Idempotency-Key` finishes what the first one did not, on the same tickets, and changes nothing twice.

### Export

| Request | Holds |
| --- | --- |
| `GET /tickets/export` | Everything that matches the filters and `sort` of `GET /tickets`. `page` and `pageSize` are refused |
| `POST /tickets/export` with `{ "ids": […], "sort": "…" }` | These 1 to 500 tickets. Any that the caller cannot see are left out |

The answer is UTF-8 CSV with a byte order mark, as RFC 4180 describes it. Times are in the organisation's time zone, which the headings name. The SLA deadline is the last column, and empty where the caller does not work on the ticket. Cells that a spreadsheet would read as a formula start with `'`. The statuses `PendingCustomer` and `PendingInternal` appear as "Pending customer" and "Pending internal"; the interface words them as "Waiting for requester" and "Waiting internally".

The file is written while it is read. If that fails, the connection breaks without completing the response, so a client must treat a transfer error as "no file". One person can run two exports at a time; a third gets 429.

### Saved views and queues

- A saved view is `{ "name", "filter", "sort" }`, with `filter` as in a bulk change. Names are unique for each person, who can keep 50. `PUT` replaces all three.
- Filters are checked when saved and again when read. If they are no longer valid, `filter` is null: ignoring the invalid part would show more than the view was made for.
- Another person's view returns 404.
- `GET /queues` lists the teams of the departments the caller works in, and one entry with `team: null` where tickets have no team. It is empty for people who do not handle tickets.

### Audit log and failed work

`GET /admin/audit-log` lists who did what, newest first. What happened to tickets appears a few seconds later.

```json
{
  "id": "0197…", "occurredAt": "2027-01-30T09:00:00Z",
  "actor": { "id": "0197…", "displayName": "Ana Marković" },
  "action": "sla_policy.changed", "entityType": "SlaPolicy", "entityId": "0197…", "entityName": "Standard",
  "changes": [{ "field": "warningPercent", "from": "80", "to": "75" }]
}
```

- `actor` is null for what NEXUS did by itself.
- `action` and `entityType` can be repeated. `entityId`, `actor` (an identifier, or `none` for NEXUS), `from` and `to` cannot. Days are those of the organisation's time zone.

`GET /admin/failed-work` lists background work that failed eight times. `queue` is `AutomationEvent` for rules and escalations or `OutboxMessage` for events that others have to hear about, and `lastError` is the kind of failure. The log has the rest under the same `id`.

`POST /admin/failed-work/retry` with `{ "ids": […] }`, 1 to 100 of them, gives each its eight attempts back and answers `{ "retried": 2 }`. Work that somebody else has already had tried again is not counted.

### Notifications

`GET /notifications` lists the caller's own, newest first. It takes `page`, `pageSize` and `unread=true`. Notifications about a ticket that the caller can no longer see are left out here and in every number ([ADR 0010](adr/0010-notifications.md)).

```json
{
  "id": "0197…", "kind": "PriorityChanged",
  "ticket": { "id": "0197…", "number": "NEX-000128", "subject": "Laptop will not start" },
  "actor": { "id": "0197…", "displayName": "Ana Marković" },
  "changes": [{ "field": "priority", "from": "Medium", "to": "High" }],
  "isRead": false, "createdAt": "2027-01-30T09:00:00Z"
}
```

- `kind` is `Assigned`, `PriorityChanged`, `Commented`, `Mentioned`, `SlaApproaching`, `SlaBreached` or `Resolved`. `actor` is null for what NEXUS did by itself.
- `GET /notifications/unread-count` answers `{ "count": 99, "isMore": true }`. It stops counting at 99.
- `POST /notifications/read-all` takes `{ "through": "…" }`, the `createdAt` of the newest one shown. Later ones stay unread.
- `PUT /notifications/preferences` takes `{ "disabled": ["Commented"] }`. Everything else is on. Requesters are offered only the kinds that can reach them.

### Administration

[ADR 0011](adr/0011-administration.md) says who may change whom, and what happens to tickets and rules.

| Topic | Rule |
| --- | --- |
| Lists | `page`, `pageSize` and `sort`. `/users` also takes `search`, `isActive` and `role`, which can be repeated; `/teams/overview` and `/categories/overview` take `departmentId` and `isActive`, `/departments/overview` takes `isActive`, `/customers` takes `search` |
| Changes | `PUT` replaces everything and needs `version` |
| Person | `{ "role", "isActive", "version" }`. `mayChange` in the answer says whether the caller could |
| Role | `{ "permissions": […], "version" }`. `allowed` is what the role can be given at all, `mayGrant` and `mayChange` what this caller may do with it |
| Department | `key` is set once, when it is created. Teams and categories stay in their department |
| Members | `PUT` and `DELETE` can be repeated without harm and take no version |
| `impact` | How many open tickets, people, rules, escalations, saved views and help articles a deactivation concerns, and `blocker`, the reason why it would be refused now |
| Settings | `{ "timeZone": "Europe/Belgrade", "version": 3 }`. A new time zone recalculates open deadlines |

| `code` | Status | Meaning |
| --- | --- | --- |
| `auth.forbidden` | 403 | Also: the person or role has access that the caller lacks, or it is the caller's own |
| `user.last_super_admin` | 422 | Nobody else could restore access |
| `role.fixed` | 422 | SuperAdmin always has every permission |
| `department.in_use`, `team.in_use` | 422 | Open tickets are in the way, or it is the last active one |
| `team.inactive` | 422 | Activate the team before adding people |
| `team.not_staff` | 422 | A requester or a deactivated person cannot join a team |

### Articles

`GET /articles` returns what the caller can see: everything that is published, and the drafts that they can change. A draft of others answers 404.

| Topic | Rule |
| --- | --- |
| List filters | `search`, `state`, `categoryId` and `departmentId`, which accepts `none` for articles of the whole organisation. All but `search` can be repeated |
| Sort fields | `title`, `state`, `updatedAt`. Without `sort`, a search puts the best matches first, and any other list the latest |
| Article | `title` up to 160 characters, `body` up to 20,000, `departmentId`, `categoryId` and `state` (`Draft` or `Published`). Leave out `departmentId` for the whole organisation, which only roles that see all of it may do. `PUT` replaces everything and needs `version` |
| `body` | Markdown as somebody typed it, with whatever they typed. **It is not safe to use as HTML.** [ADR 0012](adr/0012-knowledge-base.md) lists what the web app shows |
| Moving | Needs the right to write for both departments, otherwise 403 |
| Not active | A department or category that is no longer active can stay on an article that has it, and gives 400 for any other |
| `suggestions` | Up to three published articles, `{ "id", "title" }`, whose titles share a word with the subject. An empty list when there are none |
| `abilities` | `{ "write", "writeForEverybody" }`: whether the caller can write for any department, and for the whole organisation. `mayChange` says it for one article |

### Reports

All three take the `range`, `from` and `to` of the dashboard. [What the reports count](dashboard-metrics.md#reports) defines the numbers.

| Report | Holds |
| --- | --- |
| `/reports/service` | A row for each `groupBy` (`Department`, `Team` or `Category`), and `totals` of all rows. Sort by `name`, `created`, `resolved`, `averageResolution`, `firstResponse`, `resolution` or `open` |
| `/reports/agents` | A row for each agent. Sort by `name`, `resolved`, `averageResolution` or `open` |
| `/reports/trends` | Points as in the dashboard, with `backlog` and `sla` |

### Dashboard

`summary`, `trends`, `breakdowns` and `performance` report on a period. `workload` and `activity` describe the present and take no parameters. [What the dashboard and the reports count](dashboard-metrics.md) defines every number.

| Parameter | Rule |
| --- | --- |
| `range` | `Today`, `Last7Days`, `Last30Days` (the default), `Last90Days` or `Custom` |
| `from`, `to` | Days such as `2027-01-31`, both included. Required with `Custom` and refused otherwise. At most 366 days, and not in the future |

The answer repeats the period as the server understood it. `from` and `to` can be given to the date filters of `GET /tickets` unchanged:

```json
{
  "period": { "from": "2027-01-01", "to": "2027-01-30", "today": "2027-01-30", "timeZone": "Europe/Belgrade" },
  "created": { "current": 31, "previous": 12 },
  "resolved": { "current": 8, "previous": 9 },
  "averageResolutionMinutes": { "current": 3024, "previous": null },
  "slaCompliance": { "current": { "met": 42, "missed": 8 }, "previous": { "met": 9, "missed": 1 } },
  "open": 25,
  "unassigned": 7,
  "overdue": 2,
  "slaBreached": 3,
  "calculatedAt": "2027-01-30T09:00:00Z"
}
```

- An average is `null` when nothing was resolved.
- `slaCompliance` and `slaBreached` are `null` for people who work in no department.
- `trends.bucketSize` is `Hour`, `Day`, `Week` or `Month`. Each point has its first and last day, and `startsAt`, the exact moment it begins. Only `startsAt` tells the two equal hours of an autumn night apart.
- `performance.departmentIds` are the departments that were counted. Use them with `assignee` to list what an agent has open.
