# 09. Caching and performance

[← Background jobs](08-background-jobs-and-events.md) · Next: [Security](10-security-architecture.md)

## The layers between a screen and the database

```mermaid
flowchart LR
    A["Screen"] --> B["TanStack Query<br/>in the browser tab"]
    B --> C["HybridCache<br/>inside the API"]
    C --> D[("Redis<br/>shared by all instances")]
    C --> E[("PostgreSQL")]
    B -->|"most requests, for example tickets"| E
```

A **cache** is a copy that is faster to reach than the original. Every cache raises one question: *how old may the copy be?* NEXUS answers it for each kind of data. **Tickets themselves are never cached on the server**, only in the browser and only for seconds.

## Component: HybridCache with Redis

1. **What is it?** `HybridCache` is a .NET class that joins a cache in memory with a *distributed* cache, here Redis. **Distributed caching** means that all API instances share one cache.
2. **Why does it exist?** Permissions are needed on *every* request. Asking the database each time would be wasteful.
3. **What problem does it solve?** Fewer database queries. It also prevents a "stampede": if 50 requests in one instance miss the same key, only one loads it.
4. **Which components does it talk to?** Redis, and PostgreSQL when something is missing.
5. **Which files implement it?** `AddCaching` in [DependencyInjection.cs](../../backend/src/Nexus.Infrastructure/DependencyInjection.cs), and the three users below.
6. **What happens when it runs?** See the diagram.
7. **Analogy.** A shared whiteboard in the office. Before you walk to the archive, you look at the board.
8. **What to learn next.** Cache-aside, time to live (TTL), invalidation, cache stampede.

```mermaid
sequenceDiagram
    participant R as Request
    participant H as HybridCache
    participant K as Redis
    participant D as PostgreSQL
    R->>H: GetOrCreateAsync with key
    H->>K: read
    alt found
        K-->>H: value
    else missing, or Redis is down
        H->>D: load, in a scope of its own
        D-->>H: value
        H->>K: store with a time limit
    end
    H-->>R: value
```

### What is cached

| What | Key (after the prefix `nexus:`) | Kept for | Removed early? | File |
| --- | --- | --- | --- | --- |
| A user's roles and permissions | `perm:{userId}` | 60 s, Redis only | Yes, when a role or user changes | [UserAccessReader.cs](../../backend/src/Nexus.Infrastructure/Identity/UserAccessReader.cs) |
| Departments, teams, categories for lists | `ref:{org}:{kind}` | 10 min, Redis only | Yes, by `ForgetAsync` after a change | [ReferenceDataReader.cs](../../backend/src/Nexus.Application/Features/Directory/ReferenceDataReader.cs) |
| Dashboard and reports | `dash:{org}:{scope}:{report}:{period}` | 60 s in Redis, 30 s in memory | No, they expire | [DashboardCache.cs](../../backend/src/Nexus.Application/Features/Dashboard/DashboardCache.cs) |

**Why is the memory layer mostly switched off?** When an administrator removes a role, one instance deletes the copy in Redis. It could not delete copies in the memory of other instances. So only dashboard numbers, which are never removed early, may stay in memory.

**The `scope` in the dashboard key is a security feature.** Two people share a cached report only if they see exactly the same tickets. `TicketViewer.Scope` describes that set ([TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs)). Without it, an agent could receive the numbers of an administrator.

The activity list of the dashboard is not cached.

### When Redis fails

Redis is optional while the system runs. The connection uses short timeouts (`ConnectTimeout` 2 s, `AsyncTimeout` 1 s, no waiting queue), requests continue with PostgreSQL, and `/health/ready` reports `Degraded`, not `Unhealthy`. [RedisOutageLog.cs](../../backend/src/Nexus.Infrastructure/Caching/RedisOutageLog.cs) keeps the log readable during an outage. The price: a removed permission can stay valid for up to a minute, and an old name can stay visible for up to ten, if the removal from the cache failed.

A connection string for Redis is still **required** at start-up.

## How the database stays fast

| Technique | Explanation | Where |
| --- | --- | --- |
| Partial indexes | Index only the rows that a query needs | [TicketConfiguration.cs](../../backend/src/Nexus.Infrastructure/Persistence/Configurations/TicketConfiguration.cs), [SlaConfiguration.cs](../../backend/src/Nexus.Infrastructure/Persistence/Configurations/SlaConfiguration.cs) |
| Full-text search | A computed `tsvector` column with a GIN index, not `LIKE '%text%'` | [TextSearch.cs](../../backend/src/Nexus.Infrastructure/Persistence/TextSearch.cs) |
| Projections | `Select` reads only the needed columns into a read model | [TicketReader.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketReader.cs), [ListTicketsHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/ListTicketsHandler.cs) |
| Paging | At most 100 rows per page | [PagedResult.cs](../../backend/src/Nexus.Application/Common/PagedResult.cs) |
| No tracking | `AsNoTracking` for reading saves memory and time | [TicketReader.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketReader.cs) |
| Streaming | An export sends rows while reading them, and never holds all in memory | [ExportTickets.cs](../../backend/src/Nexus.Application/Features/Tickets/ExportTickets.cs), [StreamingStrategy.cs](../../backend/src/Nexus.Infrastructure/Persistence/StreamingStrategy.cs) |
| Batches | Clean-up in steps of 1,000; policy changes in large statements | [CleanupJob.cs](../../backend/src/Nexus.Infrastructure/Automation/CleanupJob.cs), [AutomationSql.cs](../../backend/src/Nexus.Infrastructure/Automation/AutomationSql.cs) |

## How the browser stays fast

- **Code splitting:** each page is a separate file, loaded when needed ([routes.tsx](../../frontend/src/app/routes.tsx)).
- **Early loading:** route loaders start requests while the page code is still downloading.
- **A stable `framework` file:** React and the router are in one chunk that stays in the browser's cache between releases ([vite.config.ts](../../frontend/vite.config.ts)).
- **Previous data stays visible** while the next page of a list loads (`keepPreviousData`).

## What has been measured

[performance.md](../../docs/performance.md) reports measurements by the project from 27 December 2026, on one Windows machine with 100,000 tickets. Some examples (95th percentile: 95 of 100 requests were at least this fast):

| Request | Target | Measured |
| --- | --: | --: |
| Ticket list, default order | 200 ms | 39 ms |
| Open one ticket | 200 ms | 6 ms |
| Dashboard summary, 30 days, without cache | 500 ms | 202 ms |
| Delivering events | none | about 500 per second, one instance |

**These numbers were not measured again for this document.** The tools are [generate.sql](../../scripts/performance/generate.sql) and [measure.mjs](../../scripts/performance/measure.mjs).

## Limits to know

- Workers handle one queue row per transaction, and each instance has one loop per queue. More instances mean more throughput.
- Rate-limit counters are kept in each instance ([RateLimiting.cs](../../backend/src/Nexus.Api/Extensions/RateLimiting.cs)).
- Changing an SLA policy recalculates all open tickets in one transaction, and other ticket changes wait meanwhile, at most 20 seconds before they receive a 503.
- **NOT IMPLEMENTED:** output caching, a CDN, read replicas, table partitioning.
