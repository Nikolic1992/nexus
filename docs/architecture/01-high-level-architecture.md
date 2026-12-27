# 01. High-level architecture

This document explains the shape of NEXUS: which programs run, how the code is divided, and which rules hold it together. Everything here was read from the source code, not from the original plan.

[← Overview](00-system-overview.md) · Next: [Frontend](02-frontend-architecture.md)

## The running parts

```mermaid
flowchart LR
    Browser["Browser<br/>React app"]
    Proxy["One web origin<br/>Vite dev server or nginx example"]
    subgraph Process["One ASP.NET Core process: Nexus.Api"]
        Http["HTTP pipeline<br/>and controllers"]
        Workers["3 background workers"]
    end
    Pg[("PostgreSQL 17<br/>source of truth")]
    Redis[("Redis 8<br/>optional cache")]
    Disk["Folder on disk<br/>attachments"]

    Browser -->|"HTTPS, JSON, /api/v1"| Proxy
    Proxy -->|"/api/ only"| Http
    Http -->|"EF Core and SQL"| Pg
    Http -->|"HybridCache"| Redis
    Http -->|"IFileStorage"| Disk
    Workers -->|"poll and update"| Pg
```

| Part | Role | Where it is configured |
| --- | --- | --- |
| Browser app | Shows screens, sends requests, holds no rules that protect data | [main.tsx](../../frontend/src/main.tsx) |
| One origin | Makes the web app and `/api` share one address, so no CORS is needed | [vite.config.ts](../../frontend/vite.config.ts) in development, [nginx.conf](../../deploy/nginx.conf) as an example for a server |
| `Nexus.Api` process | Answers requests **and** runs the background workers | [Program.cs](../../backend/src/Nexus.Api/Program.cs) |
| PostgreSQL | Stores everything that must not be lost, including the queues | [DependencyInjection.cs](../../backend/src/Nexus.Infrastructure/DependencyInjection.cs), `AddPersistence` |
| Redis | Holds copies that may disappear at any time | [DependencyInjection.cs](../../backend/src/Nexus.Infrastructure/DependencyInjection.cs), `AddCaching` |
| Disk folder | Contents of attachments | [LocalFileStorage.cs](../../backend/src/Nexus.Infrastructure/Files/LocalFileStorage.cs) |

There is **no** message broker (RabbitMQ, Kafka), no separate worker program and no second database. The queues are PostgreSQL tables. See [Background jobs and events](08-background-jobs-and-events.md).

## Component: the modular monolith

1. **What is it?** A *monolith* is one program that is deployed as a whole. *Modular* means that its inside is divided into parts with clear borders. NEXUS has four backend projects, and inside the application project one folder per feature ([Features/](../../backend/src/Nexus.Application/Features/)).
2. **Why does it exist?** One small team, one database and one deployment do not need the cost of many services. The decision is recorded in [0001-modular-monolith.md](../../docs/adr/0001-modular-monolith.md).
3. **What problem does it solve?** Creating a ticket touches tickets, SLA, history and the outbox. In one process, all of that is a single database transaction. With separate services it would need distributed coordination.
4. **Which components does it talk to?** The browser through HTTP, PostgreSQL, Redis and the disk.
5. **Which files implement it?** [Nexus.sln](../../backend/Nexus.sln), and the four projects under [src/](../../backend/src/).
6. **What happens when it runs?** `Program.cs` registers the services of each layer (`AddApplication`, `AddInfrastructure`, `AddApi`), builds the pipeline (`UseApiPipeline`) and starts. The hosted workers start in the same process.
7. **Analogy.** One restaurant with a separate kitchen, bar and reception. They are different areas with different staff, but there is one building and one bill.
8. **What to learn next.** Monolith vs microservices, "module boundary", dependency direction.

## The four backend layers

```mermaid
flowchart TB
    Api["Nexus.Api<br/>HTTP: controllers, middleware, filters"]
    Infra["Nexus.Infrastructure<br/>EF Core, SQL, Redis, files, tokens, workers"]
    App["Nexus.Application<br/>use cases, permissions, interfaces"]
    Domain["Nexus.Domain<br/>entities and business rules"]
    Api --> Infra
    Infra --> App
    App --> Domain
```

The arrows are real project references, taken from the `.csproj` files: [Nexus.Api.csproj](../../backend/src/Nexus.Api/Nexus.Api.csproj), [Nexus.Infrastructure.csproj](../../backend/src/Nexus.Infrastructure/Nexus.Infrastructure.csproj), [Nexus.Application.csproj](../../backend/src/Nexus.Application/Nexus.Application.csproj). [Nexus.Domain.csproj](../../backend/src/Nexus.Domain/Nexus.Domain.csproj) references nothing. `Nexus.Api` reaches the application layer *through* its reference to infrastructure.

**The important trick is dependency inversion.** The application layer needs a database, but it must not depend on the infrastructure project. So it declares *interfaces* (for example `IApplicationDbContext`, `IQueueSql`, `IFileStorage` in [Interfaces/](../../backend/src/Nexus.Application/Interfaces/)), and infrastructure *implements* them (`NexusDbContext`, `QueueSql`, `LocalFileStorage`). The arrow in the code points from infrastructure to application, although calls travel the other way.

> **One honest detail.** The application layer is not free of frameworks. Its handlers use EF Core types such as `DbSet` directly, because `IApplicationDbContext` exposes them. That is a deliberate choice: there are **no repositories** ([0001-modular-monolith.md](../../docs/adr/0001-modular-monolith.md)).

## CQRS: what is and is not here

**CQRS** (Command Query Responsibility Segregation) means that code which *changes* data and code which *reads* data are separate.

| Aspect of CQRS | In NEXUS |
| --- | --- |
| Separate classes for reading and changing tickets | **Yes.** `ListTicketsHandler` reads, `CreateTicketHandler` changes |
| Reads return their own shapes, not entities | **Yes.** For example `TicketDetail` in [TicketModels.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketModels.cs) |
| A mediator library such as MediatR | **NOT IMPLEMENTED.** Controllers receive the handler they need directly |
| A separate read database | **NOT IMPLEMENTED.** Both sides use the same PostgreSQL database |
| Strict separation everywhere | **No.** Administrative features have one class with several methods, for example `TeamHandler` or `SlaPolicyHandler` |

So the accurate description is "CQRS-style handlers", not full CQRS.

## How a use case is found in the code

One feature is spread over both applications with matching names. Tickets are the best example:

```mermaid
flowchart LR
    subgraph Frontend["frontend/src/features/tickets"]
        Page["pages"] --> Options["queries and mutations"] --> ApiFile["api"]
    end
    subgraph Backend["backend/src"]
        Ctrl["Nexus.Api<br/>TicketsController"] --> Handler["Nexus.Application<br/>Features/Tickets"]
        Handler --> Entity["Nexus.Domain<br/>Ticket"]
        Handler --> Port["Nexus.Application<br/>Interfaces"]
        Impl["Nexus.Infrastructure<br/>Persistence"] -.->|implements| Port
    end
    ApiFile -->|HTTP| Ctrl
```

## Architectural decisions that shape everything else

| Decision | Consequence | Source |
| --- | --- | --- |
| One origin for web app and API | No CORS; the refresh cookie can be `SameSite=Strict` | [0004-browser-token-strategy.md](../../docs/adr/0004-browser-token-strategy.md), [AuthController.cs](../../backend/src/Nexus.Api/Controllers/AuthController.cs) |
| PostgreSQL is the only source of truth | Redis can stop and the system keeps working, more slowly | [0003-hybrid-cache.md](../../docs/adr/0003-hybrid-cache.md), [RedisHealthCheck.cs](../../backend/src/Nexus.Infrastructure/Caching/RedisHealthCheck.cs) |
| Every event is written in the transaction of its cause | Events are neither lost nor invented | [0006-outbox-and-idempotency.md](../../docs/adr/0006-outbox-and-idempotency.md), [TicketOutboxInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketOutboxInterceptor.cs) |
| Every ticket query starts from one visibility filter | An invisible ticket behaves as if it did not exist (404) | [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs) |
| Closed by default | An endpoint without attributes still needs a signed-in user | [WebApplicationExtensions.cs](../../backend/src/Nexus.Api/Extensions/WebApplicationExtensions.cs) |
| Migrations are an explicit step | A starting instance never changes the schema | `TryRunDatabaseCommandAsync` in [WebApplicationExtensions.cs](../../backend/src/Nexus.Api/Extensions/WebApplicationExtensions.cs) |

## NOT IMPLEMENTED or UNKNOWN at this level

- **NOT IMPLEMENTED:** separate worker process, message broker, API versioning library (the `v1` in the path is fixed text), push channel to the browser.
- **NOT IMPLEMENTED:** real multi-tenancy. Tables have an `organization_id`, but registration always uses the first organisation, and roles belong to the whole installation ([RegisterHandler.cs](../../backend/src/Nexus.Application/Features/Auth/RegisterHandler.cs), [IdentityConfiguration.cs](../../backend/src/Nexus.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs)).
- **UNKNOWN:** where, or whether, the system runs in production. The repository holds no deployment target.
