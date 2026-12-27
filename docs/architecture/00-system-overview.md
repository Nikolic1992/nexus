# 00. NEXUS system overview

NEXUS is a web application for **support tickets inside an organisation**. People ask for help, departments answer, and the system watches promised times (SLA), applies rules, informs people and shows reports.

These documents describe what **actually exists in the code** on 27 December 2026 (commit `61a8e4e`). They were written by reading the source, not the original plan. Two marks are used throughout:

- **NOT IMPLEMENTED**: you might expect it, or it was planned, but it is not in the code.
- **UNKNOWN**: it cannot be verified from the repository.

## The documents

| No. | Document | Answers |
| --- | --- | --- |
| 00 | This page | What is it, and what should I watch out for? |
| 01 | [High-level architecture](01-high-level-architecture.md) | Which parts are there, and why? |
| 02 | [Frontend](02-frontend-architecture.md) | How does the browser app work? |
| 03 | [Backend](03-backend-architecture.md) | How is the API built? |
| 04 | [Database](04-database-erd.md) | Which tables, keys and indexes? |
| 05 | [Authentication and authorization](05-authentication-and-authorization.md) | Who may do what? |
| 06 | [Request lifecycle](06-api-request-lifecycle.md) | What happens during one request? |
| 07 | [Ticket lifecycle](07-ticket-lifecycle.md) | What happens to a ticket? |
| 08 | [Background jobs and events](08-background-jobs-and-events.md) | What happens without a click? |
| 09 | [Caching and performance](09-caching-and-performance.md) | Why is it fast, and how old is the data? |
| 10 | [Security](10-security-architecture.md) | What protects the data? |
| 11 | [Testing and deployment](11-testing-and-deployment.md) | How is it checked and run? |
| 12 | [Glossary](12-project-glossary.md) | What does this word mean? |

**New here?** Read 01, then 07, then the rest as you need it. The glossary ends with a path for learning.

Each larger component is explained with the same eight questions: what it is, why it exists, which problem it solves, whom it talks to, which files implement it, what happens inside, an analogy, and what to learn next.

## The complete picture

```mermaid
flowchart TB
    subgraph Browser["Browser"]
        UI["React pages and forms"]
        QC["TanStack Query cache"]
        AC["API client<br/>access token in memory"]
        UI --> QC --> AC
    end

    Origin["One origin<br/>Vite in development, nginx example"]

    subgraph Api["One process: ASP.NET Core"]
        MW["Middleware<br/>id, headers, errors, token, limits, permission"]
        CT["Controllers and validation"]
        AH["Application handlers"]
        DM["Domain entities<br/>rules"]
        DB["NexusDbContext<br/>and interceptors"]
        BW["Workers<br/>SLA, rules, outbox, clean-up"]
        MW --> CT --> AH --> DM
        AH --> DB
        BW --> DM
        BW --> DB
    end

    PG[("PostgreSQL<br/>data, queues, audit log")]
    RD[("Redis<br/>permissions, lists, reports")]
    FS["Disk folder<br/>attachments"]
    OT["OpenTelemetry collector<br/>optional"]

    AC -->|"JSON over HTTP"| Origin --> MW
    DB --> PG
    MW --> RD
    AH --> RD
    AH --> FS
    Api -.->|"traces, metrics"| OT
```

**How the parts talk to each other**

| From | To | How | File |
| --- | --- | --- | --- |
| React | API | `fetch` with JSON under `/api/v1`; bearer token, and a cookie only for sign-in endpoints | [client.ts](../../frontend/src/lib/api/client.ts) |
| API | PostgreSQL | EF Core with the Npgsql driver, some handwritten SQL | [NexusDbContext.cs](../../backend/src/Nexus.Infrastructure/Persistence/NexusDbContext.cs) |
| API | Redis | `HybridCache`; continues without Redis | [DependencyInjection.cs](../../backend/src/Nexus.Infrastructure/DependencyInjection.cs) |
| API | Disk | `IFileStorage` | [LocalFileStorage.cs](../../backend/src/Nexus.Infrastructure/Files/LocalFileStorage.cs) |
| Workers | Requests | Never directly. They meet in PostgreSQL tables | [QueueRunner.cs](../../backend/src/Nexus.Application/Common/QueueRunner.cs) |
| API | Browser | Only as an answer. There is no push channel | [notification.options.ts](../../frontend/src/features/notifications/queries/notification.options.ts) |

## Component: the system as a whole

1. **What is it?** A single-page app, one API and one database, with a cache beside them.
2. **Why does it exist?** So that requests for help do not get lost in emails and chats.
3. **What problem does it solve?** Everybody sees who is responsible, how long it has taken and what was promised.
4. **Which components does it talk to?** Only its own. There is no connection to outside systems, not even to an email server.
5. **Which files implement it?** [main.tsx](../../frontend/src/main.tsx) starts the browser app, [Program.cs](../../backend/src/Nexus.Api/Program.cs) the API.
6. **What happens when it runs?** The browser loads the app, exchanges a cookie for a token, asks the API for data, and shows it. Workers act in the background.
7. **Analogy.** A post office: the counter (web app), clerks with rules (API), the archive (PostgreSQL), sticky notes for quick answers (Redis), and night staff (workers).
8. **What to learn next.** Client-server, HTTP, SQL. Then [01](01-high-level-architecture.md).

---

# Final report

## 1. Complete technology stack

| Area | Technology | Declared in |
| --- | --- | --- |
| **Frontend** | React 19, TypeScript 6.0, Vite 8 | [package.json](../../frontend/package.json) |
| Routing, data | React Router 8, TanStack Query 5 | same |
| Forms, tables | TanStack Form 1, TanStack Table 9, Zod 4 | same |
| Appearance | Tailwind CSS 4, Radix UI, Recharts 3, Lucide icons | same |
| Text | react-markdown, date-fns | same |
| **Backend** | .NET 10, ASP.NET Core with controllers | [global.json](../../global.json), [Directory.Build.props](../../backend/Directory.Build.props) |
| Data access | EF Core 10, Npgsql, snake_case naming | [Directory.Packages.props](../../backend/Directory.Packages.props) |
| Identity | ASP.NET Core Identity, JWT bearer | same |
| Validation, logs | FluentValidation 12, Serilog | same |
| Caching | HybridCache, StackExchange.Redis 2 | same |
| Observation | OpenTelemetry, health checks | same |
| API documentation | Built-in OpenAPI, Swagger UI (Development only) | same |
| **Data** | PostgreSQL 17, Redis 8 (or Garnet on Windows) | [docker-compose.yml](../../docker-compose.yml), [infra.ps1](../../scripts/infra.ps1) |
| **Tests** | xUnit v3, `WebApplicationFactory`, Vitest, Testing Library | [Directory.Packages.props](../../backend/Directory.Packages.props), [package.json](../../frontend/package.json) |
| **Automation** | GitHub Actions | [ci.yml](../../.github/workflows/ci.yml) |

## 2. Main architectural decisions

| Decision | Benefit | Price | Source |
| --- | --- | --- | --- |
| Modular monolith | One transaction, one deployment | Everything scales together | [0001-modular-monolith.md](../../docs/adr/0001-modular-monolith.md) |
| No repositories; handlers use EF Core | Less code, full power of queries | Application layer depends on EF Core | [IApplicationDbContext.cs](../../backend/src/Nexus.Application/Interfaces/IApplicationDbContext.cs) |
| Queues in PostgreSQL, no broker | Nothing to lose, nothing more to operate | Polling, about 5 seconds of delay | [0006-outbox-and-idempotency.md](../../docs/adr/0006-outbox-and-idempotency.md) |
| Permissions looked up on each request, not written in the token | Changes apply almost at once (a copy lives for 60 seconds at most) | Redis or the database is asked each time | [JwtAuthentication.cs](../../backend/src/Nexus.Api/Authorization/JwtAuthentication.cs) |
| Access token in memory, refresh token in a cookie | Hard to steal | One origin is required | [0004-browser-token-strategy.md](../../docs/adr/0004-browser-token-strategy.md) |
| One visibility filter | One place to check | Every query must remember to use it | [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs) |
| Redis is only a cache | Its failure is not an outage | Some copies can be old for a while | [0003-hybrid-cache.md](../../docs/adr/0003-hybrid-cache.md) |
| Departments through teams | No second list to maintain | You must know it to understand visibility | [0007-department-membership.md](../../docs/adr/0007-department-membership.md) |
| Polling for notifications | Simple, works with many instances | Up to a minute late | [0010-notifications.md](../../docs/adr/0010-notifications.md) |

## 3. Important dependencies

```mermaid
flowchart LR
    subgraph Required["The system does not work without"]
        P["PostgreSQL"]
        K["Auth:SigningKey"]
        S["Attachment folder"]
        O["One origin"]
    end
    subgraph Optional["The system continues without"]
        R["Redis, while running"]
        T["OpenTelemetry collector"]
    end
    N["NEXUS"] --> Required
    N -.-> Optional
```

- **Largest library dependencies:** EF Core and Npgsql in the backend, the TanStack family and React Router in the frontend. Replacing one would touch most features.
- **PostgreSQL is not interchangeable.** The code uses `SKIP LOCKED`, `ON CONFLICT`, advisory locks, `jsonb`, `tsvector`, partial indexes and triggers.
- **Versions held back on purpose** are listed with reasons in [roadmap.md](../../docs/roadmap.md).

## 4. Critical execution flows

| Flow | If it breaks | Read |
| --- | --- | --- |
| Refresh of the session | Everybody is signed out, or theft goes unnoticed | [05](05-authentication-and-authorization.md#component-refresh-token-rotation) |
| Visibility of tickets | Private data leaks | [05](05-authentication-and-authorization.md#component-resource-level-authorization) |
| Creating a ticket in one transaction | Tickets without history, SLA or notification | [07](07-ticket-lifecycle.md) |
| Outbox delivery | No notifications, holes in the audit log | [08](08-background-jobs-and-events.md#component-the-transactional-outbox) |
| SLA monitoring | Missed promises go unnoticed | [08](08-background-jobs-and-events.md#component-the-sla-monitor) |

## 5. Potential architectural risks

The rating is a judgement made while reading the code, not a measurement.

| Risk | Why | Rating |
| --- | --- | --- |
| A new query forgets `VisibleTo` | The filter is a convention that the compiler cannot enforce. Tests cover the present endpoints ([EndpointAccessTests.cs](../../backend/tests/Nexus.IntegrationTests/Auth/EndpointAccessTests.cs), [TicketVisibilityTests.cs](../../backend/tests/Nexus.IntegrationTests/Tickets/TicketVisibilityTests.cs)) | High impact, low probability |
| Attachments on local disk | With several instances, one cannot see the files of another without a shared folder ([LocalFileStorage.cs](../../backend/src/Nexus.Infrastructure/Files/LocalFileStorage.cs)) | High as soon as there are two instances |
| Nobody has deployed it in a documented way | No Dockerfile, no deployment, an untested nginx file | High before the first release |
| Workers and requests share one process | A heavy job slows down the API, and the reverse | Medium |
| One symmetric signing key, no overlap | Changing it makes all access tokens invalid at once; clients then refresh | Low to medium |
| Rate limits per instance | N instances permit N times as many attempts | Low with few instances |
| Changing an SLA policy | Other ticket changes wait while all open tickets are recalculated | Medium with very many tickets |
| Limits written twice | Zod and FluentValidation can drift apart | Low; the server decides |
| `audit_log` and `ticket_history` grow without limit | No clean-up and no partitioning | Low now, grows with time |
| Repository inside OneDrive | Synchronising can lock build files | Low; named in [roadmap.md](../../docs/roadmap.md) |

## 6. Missing or incomplete functionality

| Missing | Effect |
| --- | --- |
| Email in every form | No password reset, no verified address, notifications only inside the app |
| Accounts created by administrators, single sign-on, two factors | Everybody registers alone, with only a password |
| Virus scan of attachments | Depends on type checks alone |
| Real multi-tenancy | One organisation, although tables have `organization_id` |
| Live updates | Open pages can show old data until they load again |
| Automatic closing, reminders, scheduled reports | Must be done by hand |
| Container images, deployment, backups, alerts | The operator has to supply them |
| End-to-end tests in a real browser | Errors between the two halves can stay unnoticed |

None of these is a hidden fault. Most are listed as known limits in [README.md](../../README.md) or [roadmap.md](../../docs/roadmap.md).

## 7. Areas requiring further investigation

These points are **UNKNOWN** and need more than reading the code:

1. **Do all tests pass now?** They were read and counted, not run.
2. **Does CI succeed at present?** The workflow exists; its results were not looked at.
3. **Does the nginx example work**, together with the forwarded address, the cookie and downloads?
4. **How does it behave with several instances?** The design allows for it, and tests cover parts of it. A real installation was not observed.
5. **Are the measured times valid on your hardware?** The figures in [performance.md](../../docs/performance.md) come from one computer.
6. **How long do tickets and the audit log have to be kept**, and must personal data be erased on request? The code has no function for either, and the audit log refuses deletion.
7. **Is a restore from a backup possible?** Database and attachment folder have to match, and no procedure is written down.

## How these documents were checked

- Every linked file was matched against the files in Git.
- Names of classes, methods, tables and error codes were searched for in the source.
- Every Mermaid diagram was parsed and drawn by Mermaid 11, and parsed by Mermaid 13.
- The database diagrams were compared with [NexusDbContextModelSnapshot.cs](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/NexusDbContextModelSnapshot.cs).

When the code changes, these pages do not change by themselves. If a page and the code disagree, **the code is right**.
