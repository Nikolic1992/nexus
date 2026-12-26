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

- Lists accept `page` (from 1), `pageSize` (up to 100), `search`, `sort=-createdAt,priority` and repeated filters such as `status=Open&status=New`. An unknown sort or filter field returns 400.
- Lists return `{ "items": [], "page": 1, "pageSize": 25, "totalCount": 0 }`.
- An update includes the `version` it was based on. A mismatch returns 409.
- Creating tickets and comments accepts `Idempotency-Key`. A repeat returns the original response. The same key with a different body returns 422.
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
| 3 | `GET /tickets`, `GET /tickets/{id}` | `tickets.read` |
| 3 | `POST /tickets` | `tickets.create` |
| 3 | `PATCH /tickets/{id}` | `tickets.update` |
| 3 | `POST /tickets/{id}/assign` | `tickets.assign` |
| 3 | `POST /tickets/{id}/status` | `tickets.update`, `.close` or `.reopen`, by target |
| 3 | `DELETE /tickets/{id}` | `tickets.delete` |
| 3 | `GET`, `POST /tickets/{id}/comments`; `GET /tickets/{id}/history` | `tickets.read` |
| 3 | `PUT`, `DELETE /tickets/{id}/watch` | `tickets.read` |
| 3 | `POST /tickets/{id}/attachments`, `GET /attachments/{id}` | `tickets.update`, `tickets.read` |
| 3 | `GET /departments`, `/teams`, `/categories` | Signed in |
| 4 | `GET /dashboard/summary`, `/trends`, `/breakdowns`, `/workload`, `/activity` | `tickets.read`, scoped |
| 5 | `POST /tickets/bulk` | Per action |
| 5 | `GET /tickets/export` (streamed CSV) | `tickets.read` |
| 5 | `GET /queues`, `/saved-views` and writes | `tickets.read` |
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

Assignment and status have their own endpoints because each has its own permission, rules and history entry. `PATCH /tickets/{id}` covers only descriptive fields.
