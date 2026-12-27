# 03. Backend architecture

The backend is one ASP.NET Core program on .NET 10, divided into four projects. This document walks from the outside (HTTP) to the inside (business rules) and back out to the database.

[← Frontend](02-frontend-architecture.md) · Next: [Database](04-database-erd.md)

## Where things are

| Project | Main folders |
| --- | --- |
| [Nexus.Api/](../../backend/src/Nexus.Api/) | `Controllers`, `Middleware`, `Filters`, `Authorization`, `Extensions`, `Contracts` |
| [Nexus.Application/](../../backend/src/Nexus.Application/) | `Features` (use cases), `Interfaces`, `Identity`, `Common` |
| [Nexus.Domain/](../../backend/src/Nexus.Domain/) | `Entities`, `Sla`, `Enums`, `Common`, `Exceptions` |
| [Nexus.Infrastructure/](../../backend/src/Nexus.Infrastructure/) | `Persistence`, `Messaging`, `Automation`, `Identity`, `Caching`, `Files` |

## Component: dependency injection

1. **What is it?** *Dependency Injection* (DI) means that a class does not create the objects it needs. It lists them in its constructor, and a *container* supplies them.
2. **Why does it exist?** `CreateTicketHandler` needs a database, a clock and an SLA tracker. If it created them itself, it would be tied to one database and to the real clock.
3. **What problem does it solve?** Parts can be replaced, for example the clock (`TimeProvider`) in tests, and the lifetime of every object is managed in one place.
4. **Which components does it talk to?** All of them.
5. **Which files implement it?** [Program.cs](../../backend/src/Nexus.Api/Program.cs), [ServiceCollectionExtensions.cs](../../backend/src/Nexus.Api/Extensions/ServiceCollectionExtensions.cs) (`AddApi`), [DependencyInjection.cs](../../backend/src/Nexus.Application/DependencyInjection.cs) (`AddApplication`), [DependencyInjection.cs](../../backend/src/Nexus.Infrastructure/DependencyInjection.cs) (`AddInfrastructure`).
6. **What happens when it runs?** At start-up, types are registered with a *lifetime*. For each request the container creates a *scope*, builds the needed objects and disposes them at the end.
7. **Analogy.** A film set. The actor does not buy the props; the props department puts them in place before the scene.
8. **What to learn next.** Constructor injection, the three lifetimes, "captive dependency".

| Lifetime | Meaning | Examples here |
| --- | --- | --- |
| Singleton | One object for the whole process | `IFileStorage`, `IUserAccessReader`, `AccessTokenIssuer`, `DashboardCache`, validators |
| Scoped | One object per request, or per background pass | `NexusDbContext`, all handlers, `ISessionService`, `IQueueSql` |
| Hosted service | Started and stopped with the process | `AutomationWorker`, `OutboxWorker`, `CleanupWorker` |

A singleton must not keep a scoped object. That is why `UserAccessReader`, `DashboardCache` and `PollingWorker` receive an `IServiceScopeFactory` and open a scope when they need the database.

## Component: the middleware pipeline

1. **What is it?** *Middleware* are small steps that every request passes, one after the other. Each step can stop the request, or do something before and after the next step.
2. **Why does it exist?** Logging, errors and sign-in concern every endpoint.
3. **What problem does it solve?** Controllers do not repeat this code and cannot forget it.
4. **Which components does it talk to?** It surrounds all controllers.
5. **Which files implement it?** [WebApplicationExtensions.cs](../../backend/src/Nexus.Api/Extensions/WebApplicationExtensions.cs) (`UseApiPipeline`), [CorrelationIdMiddleware.cs](../../backend/src/Nexus.Api/Middleware/CorrelationIdMiddleware.cs), [SecurityHeadersMiddleware.cs](../../backend/src/Nexus.Api/Middleware/SecurityHeadersMiddleware.cs), [GlobalExceptionHandler.cs](../../backend/src/Nexus.Api/Middleware/GlobalExceptionHandler.cs).
6. **What happens when it runs?** The order below is the order in the code.
7. **Analogy.** Airport control: check-in, security, passport, gate. The order matters, and at each point you can be stopped.
8. **What to learn next.** ASP.NET Core middleware, and why order matters.

```mermaid
flowchart TB
    A["1. Forwarded headers<br/>real address behind a trusted proxy"] --> B["2. CorrelationIdMiddleware<br/>gives the request an id"]
    B --> C["3. SecurityHeadersMiddleware"]
    C --> D["4. Serilog request logging"]
    D --> E["5. Exception handler<br/>and status code pages"]
    E --> F["6. Authentication<br/>who are you?"]
    F --> G["7. Rate limiter<br/>too many requests?"]
    G --> H["8. Authorization<br/>may you?"]
    H --> I["9. Controller<br/>with ValidationFilter"]
```

Rate limiting comes *after* authentication because some limits are counted per person, not per address.

Step 6 only finds out who is calling. It does not stop anybody. A missing or invalid token is refused with 401 in step 8, so that endpoints marked `[AllowAnonymous]`, such as sign-in, can work without one.

## Component: controllers

1. **What is it?** Classes that translate between HTTP and C#.
2. **Why does it exist?** Business code should not know about routes, status codes or cookies.
3. **What problem does it solve?** The use cases stay testable and independent of the web.
4. **Which components does it talk to?** Exactly one handler per action, received with `[FromServices]`.
5. **Which files implement it?** 19 files in [Controllers/](../../backend/src/Nexus.Api/Controllers/), for example [TicketsController.cs](../../backend/src/Nexus.Api/Controllers/TicketsController.cs).
6. **What happens when it runs?** ASP.NET Core reads JSON into a request object, the validation filter checks it, and the action calls `HandleAsync` with the user's identifier from `User.GetUserId()` ([NexusClaims.cs](../../backend/src/Nexus.Api/Authorization/NexusClaims.cs)).
7. **Analogy.** A waiter who takes the order and brings the food, but does not cook.
8. **What to learn next.** Routing attributes, model binding, HTTP status codes.

## Component: validation

There are three levels, and each answers a different question:

| Level | Question | Where | Answer when it fails |
| --- | --- | --- | --- |
| Request shape | Is the subject empty or too long? | FluentValidation classes such as `CreateTicketRequestValidator` in [TicketValidators.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketValidators.cs), run by [ValidationFilter.cs](../../backend/src/Nexus.Api/Filters/ValidationFilter.cs) | 400 |
| Against the database | Does this team belong to this department? | Handlers and [TicketReferences.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketReferences.cs), throwing `RequestValidationException` | 400 |
| Business rules | May a closed ticket be edited? | Entities, throwing `DomainException` | 422 |

1. **What is it?** Checks that stop wrong data before it is saved.
2. **Why does it exist?** The browser's own checks can be bypassed by anybody who calls the API directly.
3. **What problem does it solve?** Bad input gets a clear message for each field.
4. **Which components does it talk to?** The filter finds validators in the DI container. Forms in the browser show the messages.
5. **Which files implement it?** See the table, and [ValidationRules.cs](../../backend/src/Nexus.Application/Common/ValidationRules.cs) for shared rules.
6. **What happens when it runs?** For every action argument the filter looks for an `IValidator<T>`. It collects *all* errors and converts names such as `DueAt` to `dueAt`.
7. **Analogy.** A form is first checked for empty boxes, then against the records, then against the law.
8. **What to learn next.** FluentValidation, defence in depth.

A related filter, [RejectUnknownQueryAttribute.cs](../../backend/src/Nexus.Api/Filters/RejectUnknownQueryAttribute.cs), refuses unknown query parameters where it is applied, so a misspelled filter is an error and not silently "all tickets".

## Component: exception handling

1. **What is it?** One class that turns every exception into a standard error answer.
2. **Why does it exist?** Clients need one predictable shape, and internal details must not leak.
3. **What problem does it solve?** No `try/catch` in controllers.
4. **Which components does it talk to?** It receives what handlers, entities and EF Core throw. The frontend class `ApiError` reads the result.
5. **Which files implement it?** [GlobalExceptionHandler.cs](../../backend/src/Nexus.Api/Middleware/GlobalExceptionHandler.cs), [ApplicationExceptions.cs](../../backend/src/Nexus.Application/Common/ApplicationExceptions.cs), [DomainException.cs](../../backend/src/Nexus.Domain/Exceptions/DomainException.cs).
6. **What happens when it runs?** `Describe` chooses the status. The answer is *ProblemDetails* (RFC 9457) with `title`, `detail`, a stable `code` and a `traceId`.
7. **Analogy.** One complaints desk that answers on the same form each time.
8. **What to learn next.** RFC 9457, HTTP 4xx vs 5xx.

| Exception | Status | Meaning |
| --- | --- | --- |
| `RequestValidationException` | 400 | Input refused, with messages per field |
| `AccessDeniedException` | 403 | You may see it but not do this |
| `NotFoundException` | 404 | Does not exist, **or you may not know that it exists** |
| `DbUpdateConcurrencyException` | 409 | Somebody else changed it first |
| `IdempotencyException` | 409 or 422 | The key is in use, or was used for something else |
| `DomainException` | 422 | A business rule forbids it |
| `BusyException` | 503 | A lock took too long; try again |
| anything else | 500 | Unexpected; logged with the exception |

## Component: application handlers

1. **What is it?** One class per use case, with a `HandleAsync` method. Some administrative classes hold several methods.
2. **Why does it exist?** To know where a use case lives, and to change it without touching others.
3. **What problem does it solve?** Avoids huge "service" classes in which everything depends on everything.
4. **Which components does it talk to?** `IApplicationDbContext`, domain entities, and shared helpers such as `SlaTracker`.
5. **Which files implement it?** [Features/](../../backend/src/Nexus.Application/Features/); a good first example is [CreateTicketHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/CreateTicketHandler.cs).
6. **What happens when it runs?** Typically: read who is asking (`TicketViewerReader`), open a transaction, load through the visibility filter, check permission and version, call the entity, save, return a read model.
7. **Analogy.** Recipe cards. Each card describes one dish completely.
8. **What to learn next.** CQRS, vertical slices. See [what NEXUS uses of CQRS](01-high-level-architecture.md#cqrs-what-is-and-is-not-here).

The classes behind "create a ticket":

```mermaid
classDiagram
    direction LR
    class TicketsController {
        +Create(request, idempotencyKey, handler)
    }
    class CreateTicketHandler {
        +HandleAsync(userId, request, idempotencyKey)
    }
    class IIdempotentExecutor {
        <<interface>>
        +ExecuteAsync(request, operation)
    }
    class IdempotentExecutor
    class IApplicationDbContext {
        <<interface>>
        +SaveChangesAsync()
        +ExecuteInTransactionAsync(operation)
        +StreamAsync(query)
    }
    class NexusDbContext
    class TicketViewerReader {
        +GetAsync(userId)
    }
    class TicketReferences {
        +ResolvePlacementAsync()
        +ResolveCategoryAsync()
        +ResolveTagsAsync()
        +ResolveDueDate()
    }
    class TicketReader {
        +FindAsync(viewer, ticketId)
    }
    class SlaTracker {
        +FollowAsync(ticket, now)
        +AnswerAsync(ticketId, authorId, now)
    }
    class Ticket {
        +Create(details, actorId, now)
    }
    TicketsController ..> CreateTicketHandler
    CreateTicketHandler --> IIdempotentExecutor
    CreateTicketHandler --> IApplicationDbContext
    CreateTicketHandler --> TicketViewerReader
    CreateTicketHandler --> TicketReferences
    CreateTicketHandler --> TicketReader
    CreateTicketHandler --> SlaTracker
    CreateTicketHandler ..> Ticket
    IIdempotentExecutor <|.. IdempotentExecutor
    IApplicationDbContext <|.. NexusDbContext
```

## Component: domain entities

1. **What is it?** Classes for the business itself: `Ticket`, `SlaTracking`, `Article` and others.
2. **Why does it exist?** Rules such as "a closed ticket cannot be edited" must hold, whichever use case runs.
3. **What problem does it solve?** Setters are private, so nobody can change `Status` without the check in `ChangeStatus`.
4. **Which components does it talk to?** None. The domain project has no references. EF Core reads and writes entities from outside.
5. **Which files implement it?** [Entities/](../../backend/src/Nexus.Domain/Entities/), [Sla/](../../backend/src/Nexus.Domain/Sla/); base class [Entity.cs](../../backend/src/Nexus.Domain/Common/Entity.cs); text checks [Guard.cs](../../backend/src/Nexus.Domain/Common/Guard.cs).
6. **What happens when it runs?** `Ticket.ChangeStatus` checks the transition, sets timestamps, adds a history entry and raises `Version`, all in memory. Saving is the handler's job.
7. **Analogy.** A chess piece that knows how it may move, no matter who plays.
8. **What to learn next.** Encapsulation, rich vs anaemic domain model, aggregates.

## Component: EF Core and database access

1. **What is it?** Entity Framework Core translates C# queries (LINQ) into SQL and database rows into objects.
2. **Why does it exist?** To write queries with type checking and to keep the schema in code.
3. **What problem does it solve?** Less hand-written SQL; schema changes are versioned as *migrations*.
4. **Which components does it talk to?** PostgreSQL, through the Npgsql driver.
5. **Which files implement it?** [NexusDbContext.cs](../../backend/src/Nexus.Infrastructure/Persistence/NexusDbContext.cs), [Configurations/](../../backend/src/Nexus.Infrastructure/Persistence/Configurations/), [Migrations/](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/).
6. **What happens when it runs?** The *change tracker* remembers loaded objects. `SaveChangesAsync` compares them, lets three interceptors add rows, and sends the SQL in one transaction.
7. **Analogy.** An interpreter who also takes notes of everything you changed during the conversation.
8. **What to learn next.** Change tracking, `AsNoTracking`, projections with `Select`, migrations.

**The three interceptors** run inside every save:

| Interceptor | Adds |
| --- | --- |
| [AuditTimestampInterceptor.cs](../../backend/src/Nexus.Infrastructure/Persistence/AuditTimestampInterceptor.cs) | `created_at` and `updated_at` |
| [TicketOutboxInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketOutboxInterceptor.cs) | One outbox message for each new history entry |
| [TicketAutomationInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketAutomationInterceptor.cs) | An automation event when a *person* opens a ticket or changes its department, category or priority |

**Transactions.** `ExecuteInTransactionAsync` wraps the work in EF Core's retry strategy (up to three retries after a lost connection), clears the change tracker, begins, runs and commits. Because the work can run again, it must not have effects outside the database.

**Handwritten SQL** exists where LINQ cannot say what is needed, mostly row locks: [TicketSql.cs](../../backend/src/Nexus.Infrastructure/Persistence/TicketSql.cs), [QueueSql.cs](../../backend/src/Nexus.Infrastructure/Messaging/QueueSql.cs), [AutomationSql.cs](../../backend/src/Nexus.Infrastructure/Automation/AutomationSql.cs), [AdministrationSql.cs](../../backend/src/Nexus.Infrastructure/Persistence/AdministrationSql.cs), [ArticleSql.cs](../../backend/src/Nexus.Infrastructure/Persistence/ArticleSql.cs). Values are passed through C# interpolated strings that EF Core turns into SQL parameters, not into text.

## NOT IMPLEMENTED

- MediatR or another mediator, repositories, AutoMapper.
- Domain events as in-memory objects. The history entry plays that part; the interceptor turns it into an outbox message.
