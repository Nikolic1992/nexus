# 12. Project glossary

Short explanations of the words used in the code and in these documents. "In NEXUS" says where you meet the idea.

[← Testing and deployment](11-testing-and-deployment.md) · [Overview](00-system-overview.md)

## Ten ideas to understand first

| Idea | In one sentence | In NEXUS |
| --- | --- | --- |
| **Dependency Injection** | A class receives what it needs and does not create it | [DependencyInjection.cs](../../backend/src/Nexus.Infrastructure/DependencyInjection.cs), [03](03-backend-architecture.md#component-dependency-injection) |
| **Middleware** | A step that every request passes | [WebApplicationExtensions.cs](../../backend/src/Nexus.Api/Extensions/WebApplicationExtensions.cs), [03](03-backend-architecture.md#component-the-middleware-pipeline) |
| **Modular monolith** | One program with clear inner borders | [Features/](../../backend/src/Nexus.Application/Features/), [01](01-high-level-architecture.md#component-the-modular-monolith) |
| **CQRS** | Reading and changing are separate code | [ListTicketsHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/ListTicketsHandler.cs) and [CreateTicketHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/CreateTicketHandler.cs), [01](01-high-level-architecture.md#cqrs-what-is-and-is-not-here) |
| **Refresh token rotation** | Each long-lived token works once, so theft shows | [SessionService.cs](../../backend/src/Nexus.Infrastructure/Identity/SessionService.cs), [05](05-authentication-and-authorization.md#component-refresh-token-rotation) |
| **Transactional outbox** | A message is saved together with its cause and sent later | [TicketOutboxInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketOutboxInterceptor.cs), [08](08-background-jobs-and-events.md#component-the-transactional-outbox) |
| **Idempotency** | Twice has the same effect as once | [IdempotentExecutor.cs](../../backend/src/Nexus.Infrastructure/Persistence/IdempotentExecutor.cs), [06](06-api-request-lifecycle.md#idempotency) |
| **Optimistic concurrency** | Nobody waits; an outdated save is refused | `EnsureVersion` in [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs), [06](06-api-request-lifecycle.md#optimistic-concurrency) |
| **Distributed caching** | All instances share one cache | [UserAccessReader.cs](../../backend/src/Nexus.Infrastructure/Identity/UserAccessReader.cs), [09](09-caching-and-performance.md#component-hybridcache-with-redis) |
| **Background worker** | Code that runs without a request | [PollingWorker.cs](../../backend/src/Nexus.Infrastructure/Automation/PollingWorker.cs), [08](08-background-jobs-and-events.md#component-the-background-workers) |

## Business words

| Word | Meaning |
| --- | --- |
| **Ticket** | One request for help, with a number such as `NEX-000128` ([TicketNumber.cs](../../backend/src/Nexus.Domain/Entities/TicketNumber.cs)) |
| **Requester** | The person who needs something. Also the name of a role |
| **Assignee** | The person who works on the ticket |
| **Department, team, category** | Where a ticket belongs. A team and a category belong to one department |
| **Triage** | Deciding who handles a new ticket and how urgent it is |
| **Queue** | On the screen: tickets that wait for a team. In the code also: a table of waiting work |
| **SLA** | The promised times for the first answer and the solution |
| **SLA policy, target** | The rules for a department; one promised time for one priority |
| **Breach** | A missed target |
| **Escalation** | What happens automatically when a target is close or missed |
| **Workflow rule** | "If the ticket looks like this, assign it or change its priority" |
| **Internal note** | A comment that the requester cannot see |
| **Watcher** | Somebody who follows a ticket without working on it |
| **Saved view** | A stored combination of filters |
| **Article** | A page of the knowledge base, `Draft` or `Published` |

## Backend words

| Word | Meaning | Example |
| --- | --- | --- |
| **Advisory lock** | A lock on a number, not on a row; its meaning is agreed by the programs | `LockRulesAsync` in [AutomationSql.cs](../../backend/src/Nexus.Infrastructure/Automation/AutomationSql.cs) |
| **Aggregate** | Objects that change only together, through one main object | [Ticket.cs](../../backend/src/Nexus.Domain/Entities/Ticket.cs) |
| **Append only** | Rows can be added, never changed | `audit_log` |
| **Change tracker** | EF Core's memory of what was loaded and changed | [NexusDbContext.cs](../../backend/src/Nexus.Infrastructure/Persistence/NexusDbContext.cs) |
| **Claim** | One statement about a user, such as a permission | [NexusClaims.cs](../../backend/src/Nexus.Api/Authorization/NexusClaims.cs) |
| **Consumer** | Code that reacts to a message | [TicketNotifier.cs](../../backend/src/Nexus.Application/Features/Notifications/TicketNotifier.cs) |
| **Correlation id** | A number that joins all log lines of one request | [CorrelationIdMiddleware.cs](../../backend/src/Nexus.Api/Middleware/CorrelationIdMiddleware.cs) |
| **DTO, read model** | A shape made for transport, not for rules | `TicketDetail` in [TicketModels.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketModels.cs) |
| **Execution strategy** | EF Core repeats a transaction after a lost connection | `ExecuteInTransactionAsync` |
| **Filter** (MVC) | A step around one controller action | [ValidationFilter.cs](../../backend/src/Nexus.Api/Filters/ValidationFilter.cs) |
| **Handler** | The class for one use case | [CreateTicketHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/CreateTicketHandler.cs) |
| **Interceptor** | Code that EF Core runs before saving | [AuditTimestampInterceptor.cs](../../backend/src/Nexus.Infrastructure/Persistence/AuditTimestampInterceptor.cs) |
| **Invariant** | A statement that must always be true | "A closed ticket cannot be edited" |
| **JWT** | A signed text that proves an identity | [AccessTokenIssuer.cs](../../backend/src/Nexus.Infrastructure/Identity/AccessTokenIssuer.cs) |
| **Migration** | A versioned change of the database schema | [Migrations/](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/) |
| **Permission** | The right to do one kind of thing | [Permissions.cs](../../backend/src/Nexus.Application/Identity/Permissions.cs) |
| **Pessimistic lock** | Others wait until I have finished | `LockUserAsync` in [SessionService.cs](../../backend/src/Nexus.Infrastructure/Identity/SessionService.cs) |
| **ProblemDetails** | The standard shape of an error answer | [GlobalExceptionHandler.cs](../../backend/src/Nexus.Api/Middleware/GlobalExceptionHandler.cs) |
| **Security stamp** | A value that changes with the password and makes old tokens invalid | [JwtAuthentication.cs](../../backend/src/Nexus.Api/Authorization/JwtAuthentication.cs) |
| **Soft delete** | Marked as deleted, but still stored | `Ticket.Delete` |
| **Token family** | All refresh tokens of one sign-in | [RefreshToken.cs](../../backend/src/Nexus.Domain/Entities/RefreshToken.cs) |
| **UUID version 7** | A unique identifier that begins with the time | [Entity.cs](../../backend/src/Nexus.Domain/Common/Entity.cs) |
| **Viewer** | The person asking, with everything that decides what they may see | `TicketViewer` in [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs) |

## Frontend words

| Word | Meaning | Example |
| --- | --- | --- |
| **Cache invalidation** | Marking a copy as old, so that it is loaded again | [ticket.mutations.ts](../../frontend/src/features/tickets/mutations/ticket.mutations.ts) |
| **Context** | A value that is available to everything below in the tree | [current-user.ts](../../frontend/src/features/auth/current-user.ts) |
| **Contract** | The agreed shape of an API answer | `ContractError` in [errors.ts](../../frontend/src/lib/api/errors.ts) |
| **Guard** | A check before a page opens | [route-guards.ts](../../frontend/src/features/auth/route-guards.ts) |
| **Hook** | A React function whose name starts with `use` | [use-idempotency-key.ts](../../frontend/src/features/tickets/use-idempotency-key.ts) |
| **Lazy loading** | Downloading a page only when it is needed | [routes.tsx](../../frontend/src/app/routes.tsx) |
| **Loader** | Code that runs before a page is drawn | [routes.tsx](../../frontend/src/app/routes.tsx) |
| **Mutation** | A request that changes data | [ticket.mutations.ts](../../frontend/src/features/tickets/mutations/ticket.mutations.ts) |
| **Optimistic update** | Showing the result before the server has confirmed it | `watchTicketOptions` |
| **Origin** | Scheme, host and port of an address together | [vite.config.ts](../../frontend/vite.config.ts) |
| **Query key** | The name of an entry in the cache | [ticket.keys.ts](../../frontend/src/features/tickets/queries/ticket.keys.ts) |
| **Schema** | A description of valid data that works at run time | [ticket-form.schemas.ts](../../frontend/src/features/tickets/schemas/ticket-form.schemas.ts) |
| **Server state** | Data that belongs to the server | [query-client.ts](../../frontend/src/app/query-client.ts) |
| **Stale time** | How long a copy counts as fresh | [query-client.ts](../../frontend/src/app/query-client.ts) |

## Pairs that are easy to confuse

| Pair | Difference |
| --- | --- |
| Authentication, authorization | Who are you? What may you do? |
| `401`, `403`, `404` | Not signed in. Not permitted. Not there, or you may not know |
| `400`, `422` | The input is malformed. The input is fine, but a rule forbids it |
| Idempotency, optimistic concurrency | *Same* request twice. *Different* requests at once |
| `ticket_history`, `audit_log` | For readers of the ticket. For administrators, about everything |
| Outbox message, automation event | "Tell somebody." "Do something to the ticket" |
| `staleTime`, `gcTime` | When a copy becomes old. When an unused copy is thrown away |
| Middleware, filter, interceptor | Around every request. Around an action. Around saving |

## A path for learning

1. **Follow one request.** Read [TicketsController.cs](../../backend/src/Nexus.Api/Controllers/TicketsController.cs), then [CreateTicketHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/CreateTicketHandler.cs), then [Ticket.cs](../../backend/src/Nexus.Domain/Entities/Ticket.cs), with [07](07-ticket-lifecycle.md) open beside them.
2. **Read tests as examples.** Start with [TicketTests.cs](../../backend/tests/Nexus.UnitTests/Domain/TicketTests.cs), then [TicketCommandTests.cs](../../backend/tests/Nexus.IntegrationTests/Tickets/TicketCommandTests.cs).
3. **Watch it run.** Start the system, open `/swagger` and the browser's network panel, and create a ticket.
4. **Look into the database.** After that, read the new rows in `tickets`, `ticket_history` and `outbox_messages`.
5. **Understand safety.** [05](05-authentication-and-authorization.md) and [SessionTests.cs](../../backend/tests/Nexus.IntegrationTests/Auth/SessionTests.cs).
6. **Finish with the background.** [08](08-background-jobs-and-events.md) and [OutboxTests.cs](../../backend/tests/Nexus.IntegrationTests/Operations/OutboxTests.cs). This is the hardest part, so keep it for last.
