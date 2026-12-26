# 0001. Modular monolith without repositories or a mediator

**Status:** accepted, December 2026

## Context

One team, one database and one release cycle. Ticket changes must commit together with their history and outbox rows.

## Decision

- One deployable, four projects, organised by feature inside each project.
- Application code uses `DbSet` and LINQ through `IApplicationDbContext`. There is no repository layer.
- Each use case is a plain handler class injected into its controller. There is no mediator library.

## Why

EF Core's `DbContext` is already a unit of work with composable queries. A repository over it would either hide projections, which causes over-fetching, or expose `IQueryable`, which hides nothing. A mediator adds indirection between a controller and the one class it calls, and the best-known library now needs a commercial licence. The cross-cutting work it would do is already covered by MVC filters and middleware.

## Consequences

- Application depends on EF Core. Replacing the ORM would touch the handlers. We accept that, because we also rely on PostgreSQL features.
- Queries are tested against a real database rather than mocks.
- Modules share a database, so boundaries depend on review. If a module ever needs separate scaling, its outbox events are the place to split.
