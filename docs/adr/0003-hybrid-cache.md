# 0003. HybridCache over Redis, treated as optional

**Status:** accepted, December 2026

## Context

Reference data and dashboard totals are read far more often than they change. Several API instances may run at once. When a popular key expires, many requests can miss at the same moment and all query the database.

## Decision

Use Microsoft's `HybridCache`: 30 seconds in memory, in front of Redis. Redis is never a source of truth.

## Why

It provides cache-aside, serialisation and protection against simultaneous misses behind one method. Written by hand, that is a distributed lock and a common source of bugs.

## Consequences

- **Staleness.** Removing a key clears Redis and the current instance, but not other instances' memory. Data can be up to 30 seconds old there. Permission data therefore skips the memory layer.
- **Outages.** The Redis client fails fast instead of queueing commands. The API keeps serving from the database and reports Degraded. Integration tests cover this.
- **Writes are asynchronous.** `GetOrCreateAsync` returns before Redis has been written, so another instance may miss briefly. Use `SetAsync` where that matters.
- Local development without Docker uses Microsoft Garnet, which speaks the same protocol. Hosted environments should run Redis.
