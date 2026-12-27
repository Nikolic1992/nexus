# 06. API request lifecycle

What happens between a click in the browser and the answer on the screen. This document follows one general request. [Ticket lifecycle](07-ticket-lifecycle.md) follows the creation of a ticket in detail.

[← Authentication](05-authentication-and-authorization.md) · Next: [Ticket lifecycle](07-ticket-lifecycle.md)

## A reading request: open a ticket

```mermaid
sequenceDiagram
    participant P as TicketPage
    participant Q as TanStack Query
    participant C as apiRequest
    participant M as Middleware
    participant T as TicketsController
    participant R as TicketReader
    participant D as PostgreSQL
    P->>Q: useQuery with ticketQueries.detail
    alt fresh copy in the cache
        Q-->>P: show it at once
    else
        Q->>C: fetchTicket
        C->>M: GET /api/v1/tickets/id
        M->>M: id, headers, token, limits, permission
        M->>T: GetTicket
        T->>R: GetAsync
        R->>D: SELECT with VisibleTo filter
        D-->>R: row or nothing
        R-->>T: TicketDetail, or NotFoundException
        T-->>C: 200, or 404
        C->>C: check with ticketDetailSchema
        C-->>Q: typed data
        Q-->>P: draw the page
    end
```

Files: [ticket-page.tsx](../../frontend/src/features/tickets/pages/ticket-page.tsx), [ticket.options.ts](../../frontend/src/features/tickets/queries/ticket.options.ts), [tickets.api.ts](../../frontend/src/features/tickets/api/tickets.api.ts), [client.ts](../../frontend/src/lib/api/client.ts), [WebApplicationExtensions.cs](../../backend/src/Nexus.Api/Extensions/WebApplicationExtensions.cs), [TicketsController.cs](../../backend/src/Nexus.Api/Controllers/TicketsController.cs), [TicketReader.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketReader.cs).

## Where a request can stop

```mermaid
flowchart TB
    S["Request"] --> L{"Within the rate limit?"}
    L -->|no| E429["429 with Retry-After"]
    L -->|yes| A{"Token valid?"}
    A -->|no| E401["401"]
    A -->|yes| P{"Permission?"}
    P -->|no| E403["403"]
    P -->|yes| V{"JSON and fields valid?"}
    V -->|no| E400["400 with messages per field"]
    V -->|yes| X{"Visible?"}
    X -->|no| E404["404"]
    X -->|yes| W{"Version current?"}
    W -->|no| E409["409 concurrency.conflict"]
    W -->|yes| B{"Business rule allows it?"}
    B -->|no| E422["422"]
    B -->|yes| OK["2xx"]
```

The token is *read* before the rate limit, because some limits are counted per person, but a bad token is *refused* after it, in the authorization step. Only some endpoints have a rate limit, and only changes compare versions. The order of the last three depends on the handler; for example, the check for the department's permission comes between "visible" and "version" and answers 403.

## The correlation id

Each request gets an identifier in [CorrelationIdMiddleware.cs](../../backend/src/Nexus.Api/Middleware/CorrelationIdMiddleware.cs). It is returned in the header `X-Correlation-ID`, written with every log line, and included in errors as `traceId`. [error-state.tsx](../../frontend/src/components/error-state.tsx) shows it on the screen. If somebody reports an error with this number, you can find exactly that request in the log.

## Component: idempotent execution

<a id="idempotency"></a>

1. **What is it?** **Idempotency** means: doing something twice has the same result as doing it once.
2. **Why does it exist?** The network can fail *after* the server has saved but *before* the answer arrives. The browser cannot tell whether it worked.
3. **What problem does it solve?** Pressing "Create" again does not create a second ticket.
4. **Which components does it talk to?** `CreateTicketHandler`, `AddCommentHandler`, `BulkTicketsHandler`, and the table `idempotency_records`.
5. **Which files implement it?** [IIdempotentExecutor.cs](../../backend/src/Nexus.Application/Interfaces/IIdempotentExecutor.cs), [IdempotentExecutor.cs](../../backend/src/Nexus.Infrastructure/Persistence/IdempotentExecutor.cs), in the browser [use-idempotency-key.ts](../../frontend/src/features/tickets/use-idempotency-key.ts).
6. **What happens when it runs?** See the diagram. The key and the work are in **one transaction**, so there is never a key without a result.
7. **Analogy.** You give a cheque number. If the bank receives the same cheque twice, it pays once and shows you the first receipt.
8. **What to learn next.** Idempotent HTTP methods, `INSERT ... ON CONFLICT`, "exactly once" vs "at least once".

```mermaid
sequenceDiagram
    participant W as Web app
    participant E as IdempotentExecutor
    participant D as PostgreSQL
    participant O as The real work
    W->>E: request with Idempotency-Key
    E->>D: BEGIN
    E->>D: INSERT key, ON CONFLICT DO NOTHING
    alt key is new
        E->>O: run it
        O-->>E: response
        E->>D: store response with the key
        E->>D: COMMIT
        E-->>W: response
    else key exists, same content
        E->>D: read stored response
        E-->>W: the first response again
    else key exists, other content
        E-->>W: 422 idempotency.key_reused
    else first request is still running after 5 seconds
        E-->>W: 409 idempotency.in_progress
    end
```

- The content is compared through a SHA-256 hash of operation and body.
- A key belongs to one user and is kept for 24 hours.
- On creating tickets the header is optional. The web app always sends it. Without it the work simply runs in a transaction. For bulk changes it is required.
- `useIdempotencyKey` returns the same key as long as the content is the same.

## Component: optimistic concurrency

<a id="optimistic-concurrency"></a>

1. **What is it?** A way to handle two people changing the same record. Nobody is locked out; the second save is refused if the record has changed meanwhile.
2. **Why does it exist?** Without it, the last save silently destroys the first ("lost update").
3. **What problem does it solve?** People learn that somebody was faster, and can decide again.
4. **Which components does it talk to?** Entities with `Version`, EF Core, the web app.
5. **Which files implement it?** `EnsureVersion` in [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs), [TicketConfiguration.cs](../../backend/src/Nexus.Infrastructure/Persistence/Configurations/TicketConfiguration.cs), `VersionCheck` for administrative records, [GlobalExceptionHandler.cs](../../backend/src/Nexus.Api/Middleware/GlobalExceptionHandler.cs), [use-versioned-save.ts](../../frontend/src/components/managed/use-versioned-save.ts).
6. **What happens when it runs?** The browser sends the version it saw. The handler compares. EF Core adds `WHERE version = ...` to the update, which catches two requests that both passed the first check.
7. **Analogy.** Two people edit copies of a document. The office accepts a copy only if it is based on the latest edition.
8. **What to learn next.** Optimistic vs pessimistic locking, `DbUpdateConcurrencyException`, isolation levels.

```mermaid
sequenceDiagram
    participant A as Ana
    participant B as Ben
    participant S as API
    A->>S: read ticket
    S-->>A: version 3
    B->>S: read ticket
    S-->>B: version 3
    A->>S: change, based on version 3
    S-->>A: ok, now version 4
    B->>S: change, based on version 3
    S-->>B: 409 concurrency.conflict
    B->>S: read ticket again
    S-->>B: version 4
```

Where waiting is better than refusing, NEXUS uses *pessimistic* locks instead: the user's row during a refresh, SLA rules during a policy change, administration ([AdministrationSql.cs](../../backend/src/Nexus.Infrastructure/Persistence/AdministrationSql.cs)), and queue rows.

## What reaches the browser

| Result | Shape |
| --- | --- |
| One record | JSON object |
| Lists | `items`, `page`, `pageSize`, `totalCount` ([PagedResult.cs](../../backend/src/Nexus.Application/Common/PagedResult.cs)), at most 100 per page |
| Created | 201 with a `Location` header for tickets |
| Nothing to return | 204 |
| Export | A streamed CSV file ([StreamedFileResult.cs](../../backend/src/Nexus.Api/Contracts/StreamedFileResult.cs)) |
| Error | ProblemDetails, media type `application/problem+json` |

Enums travel as words (`"InProgress"`), not as numbers. In Development the API describes itself at `/swagger`.
