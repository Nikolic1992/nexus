# Backend architecture

NEXUS is a modular monolith: one deployable API whose code is divided by layer, and by feature inside each layer.

```mermaid
flowchart LR
  Browser -->|same origin| Proxy[Static files + reverse proxy]
  Proxy -->|/api| Api[Nexus.Api]
  Api --> App[Nexus.Application]
  App --> Domain[Nexus.Domain]
  Infra[Nexus.Infrastructure] --> App
  Api -.composition root.-> Infra
  Infra --> Pg[(PostgreSQL)]
  Infra --> Redis[(Redis)]
```

| Project | Holds | May reference |
| --- | --- | --- |
| Domain | Entities, state transitions, SLA arithmetic, `DomainException` | Nothing |
| Application | One handler per use case, validators, DTOs, `IApplicationDbContext` | Domain, EF Core |
| Infrastructure | `NexusDbContext`, migrations, caching, background services | Application |
| Api | Controllers, middleware, authorization, DI composition | All |

Application references EF Core on purpose, and there are no repositories and no mediator library. [ADR 0001](adr/0001-modular-monolith.md) gives the reasons.

## Life of a request

1. `CorrelationIdMiddleware` assigns an identifier that reaches the logs, the `X-Correlation-ID` header and error bodies. `SecurityHeadersMiddleware` adds the [headers](api-contract.md#conventions) that every answer carries, also after a failure.
2. Serilog writes one structured entry per request.
3. Authentication checks the token and loads the user's current roles and permissions. Then the endpoint's permission policy runs.
4. `ValidationFilter` runs the FluentValidation validator of the request.
5. The controller calls one handler and maps the result to a status code.
6. `GlobalExceptionHandler` turns failures into problem details.

| Failure | Status | `code` |
| --- | --- | --- |
| Invalid request shape | 400, with `errors` per field | |
| `RequestValidationException`, for checks that need the database | 400, with `errors` per field | |
| `DomainException` | 422 | The rule's own code, such as `organization.invalid_time_zone` |
| `AccessDeniedException`: visible, but not for this user to change | 403 | `auth.forbidden` |
| `NotFoundException`: missing or not visible | 404 | `resource.not_found` |
| Stale `version` | 409 | `concurrency.conflict` |
| `IdempotencyException` | 409 or 422 | `idempotency.in_progress`, `idempotency.key_reused` |
| A rate limit | 429, with `Retry-After` | `request.rate_limited` |
| `BusyException`: a policy is being recalculated, or another administrative change takes too long | 503, with `Retry-After` | `server.busy` |
| Anything unexpected | 500, no details | `server.unexpected` |

## Security

**Tokens** ([ADR 0004](adr/0004-browser-token-strategy.md)). The access token is a JWT that lives 10 minutes in JavaScript memory. The refresh token is 256 random bits in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie scoped to `/api/v1/auth`. The database stores only its SHA-256 hash.

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API
  participant D as PostgreSQL
  B->>A: POST /auth/refresh (cookie R1)
  A->>D: Find hash(R1), lock its user's row
  alt R1 is active
    A->>D: Mark R1 replaced, insert R2 in the same family
    A-->>B: New access token, cookie R2
  else R1 was used under 10 seconds ago and R2 is unused
    A->>D: Revoke R2, insert R3 in the same family
    A-->>B: New access token, cookie R3
  else R1 was already used
    A->>D: Revoke the whole family
    A-->>B: 401, sign in again
  end
```

**Authorization has three levels, all on the server.**

1. *Permission policies.* `[HasPermission("tickets.assign")]` on each endpoint. Every controller endpoint requires a signed-in user unless it says `[AllowAnonymous]`, so a forgotten attribute fails closed. A test holds the list of public endpoints.
2. *Resource scope.* One query filter, `VisibleTo(viewer)`, starts every read and write of a ticket and of anything that belongs to one. An invisible ticket returns 404, because a 403 would confirm that it exists. Working on a visible ticket also requires working in its department ([ADR 0007](adr/0007-department-membership.md)).
3. *Row scope inside a ticket.* Internal notes, their files and history that would reveal them are removed in the same query filter, not in the interface.

Permissions are not stored in the JWT. They are read per request through a short-lived cache, and every change to them removes the cached copy. A changed role therefore takes effect with the next request, on every instance.

**Who may administer whom** is decided in one class, `AccessGuard`: see [Administration](#administration).

**Other controls**

| Threat | Control |
| --- | --- |
| Scripts that flood the system | Limits for each person: 60 new tickets and replies a minute, 30 uploads a minute, two exports and two bulk changes at once |
| Password guessing | Five failures lock an account for 5 minutes, counted atomically so parallel guesses all count. At most 30 attempts per minute per IP address |
| Finding out who has an account | Sign-in gives one answer, in the same time, for an unknown address, a wrong password and a locked account. Registration does reveal that an address is taken |
| SQL injection | Parameterised queries; sort and filter names map through an allowlist to expressions |
| CSRF | Only `/auth` endpoints receive the cookie; `SameSite=Strict` plus a `Sec-Fetch-Site` or `Origin` check |
| CSV formula injection | Cells whose first character, after any spaces, is `=`, `+`, `-`, `@` (or its full-width form), a tab or a line break are prefixed with `'` |
| Malicious uploads | Extension and content-signature allowlist, size limit, random stored names, downloads served as attachments |
| Log leakage | No request bodies, tokens or connection strings in logs; malformed correlation IDs are discarded |

## Consistency under concurrency

| Problem | Mechanism | Record |
| --- | --- | --- |
| Two agents edit one ticket | `version` column as EF concurrency token, sent back by the client; mismatch gives 409 | [0005](adr/0005-ticket-numbers-and-versions.md) |
| Two tickets created at once | PostgreSQL sequence. Gaps are possible; duplicates are not | [0005](adr/0005-ticket-numbers-and-versions.md) |
| Someone changes a ticket during a bulk change | Each ticket carries the version the user saw. A mismatch leaves that ticket alone and is reported | |
| A client retries a create | `Idempotency-Key` row inserted in the same transaction as the work | [0006](adr/0006-outbox-and-idempotency.md) |
| A crash between save and notify | Transactional outbox: at-least-once delivery with idempotent consumers | [0006](adr/0006-outbox-and-idempotency.md) |
| Two API instances run the same job | `FOR UPDATE SKIP LOCKED` when claiming; the work and the end of the claim are one transaction | [0006](adr/0006-outbox-and-idempotency.md), [0009](adr/0009-sla-tracking-and-automation.md) |
| Two administrators remove each other | One advisory lock for all administrative changes. The caller's own access is read again after taking it | [0011](adr/0011-administration.md) |
| A ticket goes to a team or person that is being deactivated | Shared row locks for the ticket's placement, exclusive ones for the deactivation | [0011](adr/0011-administration.md) |
| An event is delivered twice | Unique index on event and person | [0010](adr/0010-notifications.md) |
| A policy changes while tickets change | Advisory lock: shared for tickets, exclusive for policies and hours | [0009](adr/0009-sla-tracking-and-automation.md) |

The ticket change, its history row and its outbox message always share one transaction. `Ticket` records its own history when a method changes it, and an interceptor adds one outbox message per new history entry.

`EnableRetryOnFailure` is on, so an explicit transaction must run inside `Database.CreateExecutionStrategy().ExecuteAsync(...)`. EF Core throws otherwise. `ExecuteInTransactionAsync` on the context does this, and clears the change tracker before each attempt.

### Adding a command that changes a ticket

1. Read the viewer: `viewers.GetAsync(userId)`.
2. Inside `ExecuteInTransactionAsync`, call `db.LoadForChangeAsync(viewer, id)`, `viewer.Demand(permission, ticket.DepartmentId)` and `ticket.EnsureVersion(version)`, in that order.
3. Change the ticket through a method of `Ticket`, which checks the rules, records history and raises `Version`.
4. If its status, priority or department can have changed, call `SlaTracker.FollowAsync(ticket, now)`.
5. Save. For something that creates a record, run the whole operation through `IIdempotentExecutor` instead; it opens the transaction itself.

## SLA and workflow rules

[ADR 0009](adr/0009-sla-tracking-and-automation.md) explains the decisions, and [How the SLA is measured](dashboard-metrics.md#how-the-sla-is-measured) the rules.

| Part | Job |
| --- | --- |
| `WorkingCalendar` (Domain) | Adds and measures working time. Pure: hours, holidays, zone and both moments are arguments. Gives up after five years without enough working time, and then there is no deadline |
| `SlaRules`, `SlaTracking` (Domain) | Which policy applies, and what a change does to a target. Pure as well |
| `SlaTracker` | Loads both and applies them in the transaction of the ticket or policy that changed |
| `TicketAutomationInterceptor` | Queues an `automation_events` row when a person opens a ticket or changes its priority, department or category |
| `SlaMonitor` | Marks approaching and missed deadlines, and queues escalations |
| `AutomationRunner` | Takes one event at a time and runs rules or escalations |
| `AutomationWorker` | Runs both every 5 seconds in every instance |

To add a condition or an action to rules, extend `RuleFacts` or `WorkflowRuleTerms` and `AutomationRunner.ApplyAsync`. Changes must go through the methods of `Ticket` with a null actor, which keeps them from starting rules.

Tests switch the workers off (`Automation:Enabled=false`) and call the jobs themselves. Tests that need the worker have a database of their own (`JobsDatabase`), because the jobs look at the whole database. A test host must be started before several threads use it: `WebApplicationFactory` otherwise starts one server for each thread and forgets all but one.

## Background jobs

Three workers run in every instance: `AutomationWorker` (above), `OutboxWorker` and `CleanupWorker`. Each has its own loop, so a long clean-up does not delay a deadline. `PollingWorker`, their base, survives a database outage, logs it once, and stops with the host.

| Part | Job |
| --- | --- |
| `QueuedWork` (Domain) | Attempts, waiting time and giving up, for both queues |
| `QueueRunner<TWork>` | Claims one piece of work, does it and settles it in one transaction. `AutomationRunner` and `OutboxDispatcher` add only the work itself |
| `OutboxDispatcher` | Hands each message to every `IOutboxConsumer` that wants its type ([ADR 0006](adr/0006-outbox-and-idempotency.md)) |
| `CleanupJob` | Deletes old rows, 1,000 at a time |
| `FailedWorkHandler` | Lists what was given up in both queues, and has it tried again |

**To add a consumer**, implement `IOutboxConsumer` and register it in `AddApplication`. Add rows through the context and do not save. Respect `IsInternal`, and expect `ActorId` to be null.

## Notifications

[ADR 0010](adr/0010-notifications.md) explains the decisions.

| Part | Job |
| --- | --- |
| `TicketNotifier` | An `IOutboxConsumer`. Finds out whom an event concerns, who of them may see it, and who wants to hear about it |
| `INotificationChannel`, `InAppChannel` | Bring it to people. A channel runs in the delivery's transaction, so one that leaves the database only notes there what it has to send |
| `NotificationHandler` | List, unread count, reading and preferences. Every query goes through `VisibleTo(tickets, viewer)` |

To notify about another event, add it to `Interesting` and to `FindAsync`. A new kind also needs a value in `NotificationKind`, a migration for the check constraint, and its wording in the frontend. Whom the event concerns is all that `FindAsync` decides. Visibility and preferences follow for every kind alike.

## Administration

[ADR 0011](adr/0011-administration.md) has the rules and the reasons. The code is in `Features/Administration`.

| Part | Job |
| --- | --- |
| `AccessRules` | `Access.Covers`, and what each role can be given at all. Pure |
| `AccessGuard` | Takes the lock, reads the caller's present access, and refuses what goes beyond it |
| `TicketRelease` | Gives open tickets back to their team. The numbers in warnings come from the same conditions |
| `IAdministrationSql` | The locks, and the search through saved views |

**To add an administrative change:**

1. Inside `ExecuteInTransactionAsync`, start with `guard.EnterAsync(userId, permission)`. Use its `OrganizationId` in every query.
2. For anything about a person or a role, call `DemandAuthorityOver` and `DemandMayGrant`.
3. Compare `version`, change, record it with `AuditTrail`, save.
4. After the commit, call `ReferenceDataReader.ForgetAsync` for departments, teams and categories, `IUserAccessReader.GetFreshAsync` for one person, or `ForgetAsync` for many.

## Knowledge base

[ADR 0012](adr/0012-knowledge-base.md) has the rules and the reasons. The code is in `Features/Knowledge`. `ArticleAccess.VisibleTo` is the filter that every query over articles starts from, also one that only counts, because a number would reveal a draft. `MayWriteFor` and `DemandWritingFor` decide about changes and are asked for the old and the new department. What tickets and articles share in searching is in `TextSearch`.

**To add a permission** that existing roles should have, grant it in a migration, as `AddKnowledgeBase` does. `--seed` gives permissions only to roles that it creates, and to SuperAdmin.

## Audit log

What happens to tickets reaches `audit_log` through the outbox. Everything else is recorded by its handler with `AuditTrail.Record`, before saving and in the same transaction. To record a new action, add it to `AuditActions`, and compare the fields that matter with `AuditFields.Compare`. For a long text, record that it changed, with neither value. Never pass on whole entities: only fields that are written out can be kept free of secrets.

## Bulk changes

`BulkTicketsHandler` first decides which tickets it will change and stores that list under the idempotency key. Then it changes them one by one, through the same checks and `Ticket` methods as the single commands.

- Each ticket has its own transaction, so locks are short, one refusal does not undo the others, and the outbox stays complete. `ExecuteUpdate` would skip the rules, the history and the outbox.
- Each ticket also has its own idempotency record. Its key is a hash of the request's key and the ticket. A repeated request therefore skips what is done and completes the rest.
- A refusal is anything that the single command would answer with 403, 404, 409 or 422. Any other failure ends the request, and repeating it continues.
- The limit is 500 tickets. That took 1.9 seconds on a development machine with 300,000 tickets.

## Exports

`ExportTicketsHandler` starts from `TicketFilter.Apply`, as the list does, and writes rows while it reads them.

- **Reading.** With `EnableRetryOnFailure`, EF Core holds a complete result in memory before it returns the first row, even from `AsAsyncEnumerable`. Large results must go through `IApplicationDbContext.StreamAsync`, which avoids that (`StreamingStrategy`) and never repeats a query. `TicketExportTests` fails if an export is no longer streamed.
- **Writing.** Every 32 KB are sent at once, and a slow reader slows the query down.
- **Failing.** Nothing catches an error after the first bytes. Kestrel then breaks the connection, which is the only way to tell the client that the file is incomplete.
- **Measured** with 300,033 tickets, 37 MB and 0.8 seconds: the process stayed between 97 and 133 MB of private memory, against 114 MB for an export of 2,825 tickets. A slow reader made no difference.

## Caching

`HybridCache` reads and writes Redis, and merges concurrent misses for one key into a single load. [ADR 0003](adr/0003-hybrid-cache.md) covers the trade-offs.

| Data | Key | Lifetime | Invalidated by |
| --- | --- | --- | --- |
| Departments, teams, categories | `ref:{org}:…` | 10 min | `ReferenceDataReader.ForgetAsync`, after every write to them |
| User roles, permissions and security stamp | `perm:{user}` | 60 s | Sign-in, password change, and every change to the person (`IUserAccessReader.GetFreshAsync`) or to the permissions of their role (`ForgetAsync`) |
| Dashboard and reports | `dash:{org}:{scope}:{report}:{from}-{to}` | 60 s, and 30 s in memory | Expiry only |

Only the dashboard keeps anything in memory. An entry there would survive an invalidation by another instance.

Tickets are never cached: they change constantly, and stale status misleads agents. The dashboard's recent activity, the queues and notifications are not cached either.

`{scope}` is `TicketViewer.Scope`. It is `all` for people who see the whole organisation, who can share one entry. For everyone else it holds the user, because people also see tickets they asked for, and a hash of their departments, so a change of team takes effect at once. Anything that decides what a viewer sees must be part of it.

## Dashboard and reports

- Every aggregate starts from `VisibleTo(viewer)`, or from `HandledBy(viewer)` where only departments count in which the viewer works. Conditions such as "overdue" live in `TicketConditions`, which the ticket list uses too.
- `DashboardPeriod` turns a range into exact moments. `TimeZoneExtensions` in the domain handles midnight, skipped hours and repeated hours; the SLA calendar uses it too.
- Trends are one query: `width_bucket` assigns each ticket to a point through an array of boundaries. That handles days of 23 and 25 hours without any date arithmetic in SQL.
- Reports are calculated as a whole, kept for a minute, and then sorted and paged on the server. They have one row for each department, team, category or agent, so they stay small. `ReadAgentsAsync` and `DecidedTargets` serve both the dashboard and the reports.
- [What the dashboard and the reports count](dashboard-metrics.md) defines the numbers. `DashboardNumbersTests` compares all of them with separate SQL and with the ticket list, for seven people and five periods. `ReportNumbersTests` does the same for the reports.

## Observability

- Serilog writes readable text in development and compact JSON elsewhere.
- `/health/live` checks only the process. `/health/ready` returns 503 when the database is down. A cache outage reports Degraded with 200, because the API still works.
- Probes use their own connection with a 3-second limit. Going through EF Core made a failed probe take 12 seconds, because it applied the retry policy.
- **OpenTelemetry** is built in and off. With `OTEL_EXPORTER_OTLP_ENDPOINT` set, the API sends traces and metrics to that collector: requests, SQL statements without their values, each piece of background work, and the .NET runtime. Without it, nothing is collected. Logs stay with Serilog.
- `NexusTelemetry` holds the application's own traces and metrics: work done, how late it was, failures, and rows removed by the clean-up.
- Correlation IDs come from the W3C trace ID, so a log line, an error message and a trace carry the same one.
- A Redis outage is logged once when it begins and once when it ends.
- The [audit log](#audit-log) is a database table, separate from operational logs.

## Testing

| Level | Covers | Uses |
| --- | --- | --- |
| Unit | State transitions, SLA arithmetic, error mapping | No infrastructure; `FakeTimeProvider` for time |
| Integration | Security, persistence, concurrency, HTTP behaviour | The real API with real PostgreSQL and Redis |

The EF in-memory provider is not used. It ignores constraints, transactions and concurrency, which are the behaviours worth testing.
