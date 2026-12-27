# API contract

Base path `/api/v1`. The generated document at `/openapi/v1.json` is authoritative for what exists. This page records the conventions and the plan.

## Conventions

- JSON with camelCase names. Enums are strings, dates are ISO 8601 in UTC, and numbers are never quoted.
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
- A resource the caller may not see returns 404.

| Status | Used for |
| --- | --- |
| 200, 201 with `Location`, 204 | Success |
| 400 | Request failed validation |
| 401, 403 | Not signed in; signed in but lacking the permission |
| 404 | Missing or not visible |
| 409, 422 | Concurrent change; business rule violated |
| 429 | Rate limit, with `Retry-After` |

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
| 6 | `/sla/policies`, `/sla/business-hours`, `/workflow-rules` | `sla.manage` |
| 8 | `/notifications`, `/notifications/preferences` | Signed in |
| 8 | `/users`, `/admin/roles`, `/admin/audit-log`, `/admin/settings` | `users.manage`, `settings.manage` |
| 8 | Writes on `/departments` and `/teams` | `departments.manage` |
| 8 | `GET /reports/…` | `reports.read` |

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

### Tickets

Assignment and status have their own endpoints because each has its own permission, rules and history entry. `PATCH /tickets/{id}` covers subject, description, priority, category, due date and tags. A field that is left out stays as it is; `null` clears the category or the due date.

A permission alone is not enough to work on a ticket: the caller must also work in its department ([ADR 0007](adr/0007-department-membership.md)). Every ticket comes with `allowedStatuses` and `abilities`, so clients never repeat these rules.

| Topic | Rule |
| --- | --- |
| List filters | `status`, `priority`, `departmentId`, `teamId`, `categoryId`, `tag` and `assignee` can be repeated. `requester`, `watching=true`, `overdue=true`, `dueSoon=true` (the next seven days) and the days below cannot. `assignee` accepts `me` and `none`, `teamId` accepts `none`, `requester` accepts `me` |
| Days | `createdFrom`, `createdTo`, `resolvedFrom` and `resolvedTo` take days such as `2027-01-31`, first and last included, in the organisation's time zone |
| Sort fields | `number`, `subject`, `status`, `priority`, `department`, `requester`, `assignee`, `dueAt`, `createdAt`, `updatedAt` |
| `search` | Every word must begin a word of the subject or description. A ticket number such as `NEX-000128` finds that ticket, and puts it first unless `sort` says otherwise |
| Create | `requesterId`, `teamId`, `assigneeId`, `dueAt` and `tags` return 400 unless the caller works in the department. `departments[].worksHere` says where that is |
| Assign | Also transfers between teams and departments. Send the complete placement: a missing team or assignee is cleared. A new department clears the category. The answer is 204 when the caller can no longer see the ticket |
| Closed tickets | Read-only until reopened: 422 `ticket.closed` |
| Comments | `isInternal: true` writes a note that only people working in the department can read. Comments do not change `version`, and notes do not change `updatedAt`, which a requester could notice |
| History | Entries about notes, their files and related tickets are left out for people who may not see them |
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
| `bulk.too_many_tickets` | 422 | More than 500 tickets match the filter. Nothing was changed |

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

The answer is UTF-8 CSV with a byte order mark, as RFC 4180 describes it. Times are in the organisation's time zone, which the headings name. Cells that a spreadsheet would read as a formula start with `'`. The statuses `PendingCustomer` and `PendingInternal` appear as "Pending customer" and "Pending internal"; the interface words them as "Waiting for requester" and "Waiting internally".

The file is written while it is read. If that fails, the connection breaks without completing the response, so a client must treat a transfer error as "no file". One person can run two exports at a time; a third gets 429.

### Saved views and queues

- A saved view is `{ "name", "filter", "sort" }`, with `filter` as in a bulk change. Names are unique for each person, who can keep 50. `PUT` replaces all three.
- Filters are checked when saved and again when read. If they are no longer valid, `filter` is null: ignoring the invalid part would show more than the view was made for.
- Another person's view returns 404.
- `GET /queues` lists the teams of the departments the caller works in, and one entry with `team: null` where tickets have no team. It is empty for people who do not handle tickets.

### Dashboard

`summary`, `trends`, `breakdowns` and `performance` report on a period. `workload` and `activity` describe the present and take no parameters. [What the dashboard counts](dashboard-metrics.md) defines every number.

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
  "open": 25,
  "unassigned": 7,
  "overdue": 2,
  "calculatedAt": "2027-01-30T09:00:00Z"
}
```

- An average is `null` when nothing was resolved.
- `trends.bucketSize` is `Hour`, `Day`, `Week` or `Month`. Each point has its first and last day, and `startsAt`, the exact moment it begins. Only `startsAt` tells the two equal hours of an autumn night apart.
- `performance.departmentIds` are the departments that were counted. Use them with `assignee` to list what an agent has open.
