# 0003. HybridCache over Redis, treated as optional

**Status:** accepted, December 2026. Revised in Phase 7: only dashboard figures are kept in memory.

## Context

Reference data and dashboard totals are read far more often than they change. Several API instances may run at once. When a popular key expires, many requests can miss at the same moment and all query the database.

## Decision

Use Microsoft's `HybridCache` in front of Redis. Redis is never a source of truth.

Entries live **in Redis only**, unless a cache says otherwise. The one that does is the dashboard, which also keeps its figures in memory for 30 seconds.

## Why

`HybridCache` provides cache-aside, serialisation and protection against simultaneous misses behind one method. Written by hand, that is a distributed lock and a common source of bugs.

Until Phase 7, everything but permissions was also kept in memory. Removing a key clears Redis and the memory of one instance. The others would have shown a renamed team or a deactivated category for up to 30 seconds more, and reference data has to change when somebody saves it. Reading it from Redis is one short request instead of none, so little is lost. Dashboard figures are never invalidated and only expire, so memory does them no harm.

`HybridCache` can also mark entries with tags, but an instance does not hear of tags that another one invalidated. NEXUS does not use them.

## What is not cached

Tickets, and what somebody may see. The departments of a person are read from the database with every request, so leaving a team takes effect at once. Roles and permissions are cached for 60 seconds, and removed when they change.

## Consequences

- **Whoever changes cached data invalidates it**, after the commit: `ReferenceDataReader.ForgetAsync` for departments, teams and categories, `IUserAccessReader.GetFreshAsync` for a person's roles and permissions.
- **Some staleness is left.** If Redis cannot be reached at the moment of an invalidation, or another request read the database just before the change and writes to the cache just after it, the old value lives until it expires: ten minutes for reference data, 60 seconds for permissions. Commands check teams, people and categories in the database, so nothing wrong can be saved.
- **Outages.** The Redis client fails fast instead of queueing commands. Everything keeps working from the database, and `/health/ready` reports Degraded. When Redis hangs without closing its connections, the first one or two requests wait 2 to 4 seconds before the client gives it up. After that, requests take their normal time.
- **An outage is logged twice**, when it begins and when it ends (`RedisOutageLog`). The cache itself would log an error with a stack trace for every read and write, which came to 25 MB in 20 seconds of load.
- **Writes are asynchronous.** `GetOrCreateAsync` returns before Redis has been written, so another instance may miss briefly. Use `SetAsync` where that matters.
- Local development without Docker uses Microsoft Garnet, which speaks the same protocol. Hosted environments should run Redis.
