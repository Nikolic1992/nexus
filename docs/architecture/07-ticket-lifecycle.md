# 07. Ticket lifecycle

This is the most important flow in NEXUS. It touches almost every part of the system, so understanding it means understanding most of the code.

[← Request lifecycle](06-api-request-lifecycle.md) · Next: [Background jobs](08-background-jobs-and-events.md)

## Creating a ticket, from the click to the screen

### Part 1: in the browser

```mermaid
sequenceDiagram
    actor U as Person
    participant F as NewTicketPage
    participant Z as Zod schema
    participant M as createTicketOptions
    participant C as apiRequest
    participant A as API
    participant Q as Query cache
    U->>F: fills in the form, presses Create
    F->>Z: createTicketFormSchema
    alt invalid
        Z-->>F: messages next to the fields
    else valid
        F->>F: useIdempotencyKey gives a key
        F->>M: body, key, files
        M->>C: postTicket
        C->>A: POST /api/v1/tickets
        A-->>C: 201 with TicketDetail
        loop each chosen file
            M->>A: POST /api/v1/tickets/id/attachments
        end
        M->>Q: invalidate lists, this ticket, tags
        F->>U: go to the page of the new ticket
    end
```

- Files are uploaded **after** the ticket exists, one by one. A refused file does not undo the ticket; `uploadAll` returns the failures, and the next page reports them.
- This mutation may repeat itself after a network failure, because the idempotency key makes that safe.
- The cache is *invalidated*, not filled with the answer. The ticket page then loads the ticket.

Files: [new-ticket-page.tsx](../../frontend/src/features/tickets/pages/new-ticket-page.tsx), [ticket-form.schemas.ts](../../frontend/src/features/tickets/schemas/ticket-form.schemas.ts), [use-idempotency-key.ts](../../frontend/src/features/tickets/use-idempotency-key.ts), [ticket.mutations.ts](../../frontend/src/features/tickets/mutations/ticket.mutations.ts), [tickets.api.ts](../../frontend/src/features/tickets/api/tickets.api.ts).

### Part 2: in the API

```mermaid
sequenceDiagram
    participant T as TicketsController
    participant H as CreateTicketHandler
    participant E as IdempotentExecutor
    participant R as TicketReferences
    participant K as Ticket
    participant S as SlaTracker
    participant X as NexusDbContext
    participant D as PostgreSQL
    Note over T: token, rate limit, permission and<br/>ValidationFilter have passed
    T->>H: HandleAsync
    H->>D: TicketViewerReader: who is asking?
    H->>E: ExecuteAsync with key
    E->>D: BEGIN, claim the key
    H->>H: RefuseTriage
    H->>R: ResolvePlacementAsync, ResolveCategoryAsync, ResolveTagsAsync
    R->>D: hold department, team and person, check them
    H->>K: Ticket.Create
    K-->>H: ticket with history entry Created
    H->>S: FollowAsync
    S->>D: lock SLA rules (shared), read policies
    S-->>H: SLA targets added
    H->>X: SaveChangesAsync
    X->>X: interceptors add outbox message and automation event
    X->>D: INSERT everything
    H->>D: TicketReader reads the ticket back
    E->>D: store the response with the key, COMMIT
    H-->>T: TicketDetail
    T-->>T: 201 Created with Location
```

Files: [TicketsController.cs](../../backend/src/Nexus.Api/Controllers/TicketsController.cs), [CreateTicketHandler.cs](../../backend/src/Nexus.Application/Features/Tickets/CreateTicketHandler.cs), [IdempotentExecutor.cs](../../backend/src/Nexus.Infrastructure/Persistence/IdempotentExecutor.cs), [TicketReferences.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketReferences.cs), [Ticket.cs](../../backend/src/Nexus.Domain/Entities/Ticket.cs), [SlaTracker.cs](../../backend/src/Nexus.Application/Features/Sla/SlaTracker.cs), [TicketOutboxInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketOutboxInterceptor.cs), [TicketAutomationInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketAutomationInterceptor.cs), [TicketReader.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketReader.cs).

**`RefuseTriage`** refuses team, assignee, due date, tags or another requester from somebody who does not handle the tickets of that department. It refuses instead of ignoring, so that nobody believes a due date was accepted.

### What one transaction writes

```mermaid
flowchart LR
    TX["One transaction"] --> A["tickets"]
    TX --> B["ticket_history: Created"]
    TX --> C["outbox_messages: ticket.created"]
    TX --> D["automation_events: TicketChanged"]
    TX --> E["sla_tracking: up to 2 targets"]
    TX --> F["ticket_tags, ticket_assignments<br/>if given"]
    TX --> G["idempotency_records<br/>if a key was sent"]
```

Either all of these rows exist or none. That is the reason for the monolith and the single database.

### Part 3: a few seconds later

The person already has an answer. In the background:

1. `AutomationWorker` finds the automation event and applies matching workflow rules, for example "priority Critical goes to the on-call team".
2. `OutboxWorker` finds the outbox message, writes the audit log and creates notifications.
3. The bell in the browser asks for the unread count once a minute.

Steps 1 and 2 belong to separate workers, so their order is not fixed. Details are in [Background jobs](08-background-jobs-and-events.md).

## Component: the `Ticket` entity

1. **What is it?** The class that holds a ticket and all rules about changing it.
2. **Why does it exist?** The same rules must hold for a click, a bulk change and an automatic rule.
3. **What problem does it solve?** It is impossible to change a ticket through this class without a history entry and a new version.
4. **Which components does it talk to?** It creates `TicketHistoryEntry` and `TicketAssignment`. Handlers and `AutomationRunner` call it.
5. **Which files implement it?** [Ticket.cs](../../backend/src/Nexus.Domain/Entities/Ticket.cs), [TicketStatusTransitions.cs](../../backend/src/Nexus.Domain/Entities/TicketStatusTransitions.cs), [TicketHistoryEntry.cs](../../backend/src/Nexus.Domain/Entities/TicketHistoryEntry.cs), [TicketAssignment.cs](../../backend/src/Nexus.Domain/Entities/TicketAssignment.cs).
6. **What happens when it runs?** Each method checks the rule, collects the differences, calls the private `Record`, changes the fields and raises `Version`. `Edit` and `Place` return `false` if nothing differs, and then record nothing.
7. **Analogy.** A patient file in a hospital: every change is a signed entry, and nobody erases old pages.
8. **What to learn next.** Aggregate root, invariants, private setters.

```mermaid
classDiagram
    class Ticket {
        +Status
        +Priority
        +Version
        +Create(details, actorId, now)
        +Edit(edit, currentCategoryName, actorId, now)
        +ChangePriority(priority, actorId, now)
        +Place(target, before, after, actorId, now)
        +ChangeStatus(target, actorId, now)
        +Delete(actorId, now)
        +EnsureNotClosed()
    }
    class TicketStatusTransitions {
        +From(status)
    }
    class TicketHistoryEntry {
        +Create()
        +Changes
        +IsInternal
    }
    class TicketAssignment {
        +StartedAt
        +EndedAt
    }
    class SlaTracking {
        +BreachIfDue(now)
        +WarnIfClose(now)
    }
    Ticket ..> TicketStatusTransitions : asks
    Ticket "1" *-- "many" TicketHistoryEntry
    Ticket "1" *-- "many" TicketAssignment
    SlaTracking "0..2" ..> "1" Ticket : by TicketId
```

## The status of a ticket

The permitted changes are a table in [TicketStatusTransitions.cs](../../backend/src/Nexus.Domain/Entities/TicketStatusTransitions.cs). The browser never copies that table; it shows what the API allows.

```mermaid
stateDiagram-v2
    [*] --> New
    New --> Open
    New --> InProgress
    New --> Resolved
    Open --> InProgress
    Open --> PendingCustomer
    Open --> PendingInternal
    Open --> Resolved
    InProgress --> Open
    InProgress --> PendingCustomer
    InProgress --> PendingInternal
    InProgress --> Resolved
    PendingCustomer --> InProgress
    PendingCustomer --> Resolved
    PendingInternal --> InProgress
    PendingInternal --> Resolved
    Resolved --> Closed
    Resolved --> Reopened
    Closed --> Reopened
    Reopened --> InProgress
    Reopened --> PendingCustomer
    Reopened --> PendingInternal
    Reopened --> Resolved
```

| Question | Answer from the code |
| --- | --- |
| Who may change the status? | `MayMoveTo` in [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs): reopening needs `tickets.reopen` and is open to requesters; closing needs `tickets.close` in the department; everything else `tickets.update` in the department |
| What does "closed" forbid? | Editing, assigning, commenting and attaching files (`ticket.closed`) |
| What does reopening do? | Clears `ResolvedAt` and `ClosedAt`, and releases the ticket from a person who can no longer take it |
| What happens to a deleted ticket? | Only `DeletedAt` is set. No query for people returns it any more |

## Changing a ticket

All changes follow the same steps. Here is a change of status (`ChangeTicketStatusHandler` in [ChangeTicketHandlers.cs](../../backend/src/Nexus.Application/Features/Tickets/ChangeTicketHandlers.cs)):

```mermaid
flowchart TB
    A["Load through VisibleTo<br/>LoadForChangeAsync"] --> B{"May this person?<br/>MayMoveTo"}
    B -->|no| X1["403"]
    B -->|yes| C{"Same version?<br/>EnsureVersion"}
    C -->|no| X2["409"]
    C -->|yes| D{"Transition allowed?<br/>ChangeStatus"}
    D -->|no| X3["422 ticket.invalid_transition"]
    D -->|yes| E["SlaTracker.FollowAsync<br/>pause, continue or finish"]
    E --> F["SaveChangesAsync<br/>with history and outbox"]
    F --> G["Read back and answer"]
```

In the browser, `acceptTicket` puts the answer into the cache and reloads history and lists. After an error, `refreshTicket` loads the ticket again so that the person sees the present.

## SLA targets: a second state machine

A ticket has up to two targets, `FirstResponse` and `Resolution`. Each is one row in `sla_tracking` ([SlaTracking.cs](../../backend/src/Nexus.Domain/Entities/SlaTracking.cs), [SlaRules.cs](../../backend/src/Nexus.Domain/Sla/SlaRules.cs)).

```mermaid
stateDiagram-v2
    [*] --> Running: ticket created, policy has a target
    Running --> Paused: PendingCustomer, Resolution only
    Paused --> Running: work continues
    Running --> Breached: deadline passed
    Running --> Completed: answered or resolved in time
    Paused --> Completed: resolved
    Breached --> Completed: answered or resolved late
    Completed --> Running: reopened, Resolution only
    Completed --> Breached: reopened, was missed before
```

- Time is counted in **working time**. [WorkingCalendar.cs](../../backend/src/Nexus.Domain/Sla/WorkingCalendar.cs) knows opening hours, holidays and time zones.
- A target that was missed stays marked as missed, even after completion or reopening.
- The first response is completed by a public reply from anybody except the requester. An internal note does not count.
- The label on the screen (`OnTrack`, `AtRisk`, `Breached`, `Paused`) is worked out when it is read ([TicketSla.cs](../../backend/src/Nexus.Application/Features/Sla/TicketSla.cs)).

## NOT IMPLEMENTED

- Automatic closing of resolved tickets after some days.
- An automatic change of status when the requester replies to a `PendingCustomer` ticket. `AddCommentHandler` does not touch the status.
- Editing or deleting comments and attachments; restoring deleted tickets.
