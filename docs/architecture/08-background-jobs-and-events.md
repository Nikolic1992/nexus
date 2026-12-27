# 08. Background jobs and events

Some work should not keep the person waiting, and some work has no person at all, such as noticing a missed deadline. NEXUS does both in three background workers inside the API process.

[← Ticket lifecycle](07-ticket-lifecycle.md) · Next: [Caching and performance](09-caching-and-performance.md)

## Overview

```mermaid
flowchart TB
    P["A person changes a ticket"] -->|"one transaction"| AE["automation_events"]
    P -->|"the same transaction"| O["outbox_messages"]
    ST["sla_tracking<br/>deadlines"] --> SM["SlaMonitor<br/>every 5 s"]
    SM --> AE
    SM --> O
    AE --> AR["AutomationRunner<br/>every 5 s"]
    AR -->|"changes the ticket"| O
    O --> OD["OutboxDispatcher<br/>every 5 s"]
    OD --> AL["audit_log"]
    OD --> N["notifications"]
```

`SlaMonitor` and `AutomationRunner` each save in a transaction of their own. `CleanupJob`, which is not in the picture, deletes old rows once an hour.

| Worker | Job | Interval (default) |
| --- | --- | --- |
| `AutomationWorker` | First `SlaMonitor`, then `AutomationRunner` | 5 seconds |
| `OutboxWorker` | `OutboxDispatcher` | 5 seconds |
| `CleanupWorker` | `CleanupJob` | 60 minutes |

The intervals come from [AutomationOptions.cs](../../backend/src/Nexus.Infrastructure/Automation/AutomationOptions.cs). `Automation:Enabled = false` switches all three off for one instance.

## Component: the background workers

1. **What is it?** A **background worker** is code that runs beside the requests, from the start of the process to its end. In .NET it extends `BackgroundService`.
2. **Why does it exist?** Deadlines pass although nobody clicks, and notifying ten people should not slow down a reply.
3. **What problem does it solve?** One base class handles timing, errors and shutdown for all three.
4. **Which components does it talk to?** The DI container (a new scope for each step) and PostgreSQL.
5. **Which files implement it?** [PollingWorker.cs](../../backend/src/Nexus.Infrastructure/Automation/PollingWorker.cs), [AutomationWorker.cs](../../backend/src/Nexus.Infrastructure/Automation/AutomationWorker.cs) (contains all three workers).
6. **What happens when it runs?** `ExecuteAsync` runs a pass, waits for a `PeriodicTimer`, and repeats. Inside a pass, each job repeats until it has nothing left. An error ends that job's pass, is logged *once per outage*, and is tried again at the next tick.
7. **Analogy.** A caretaker who walks a round every five minutes, and stays in a room until its work is done.
8. **What to learn next.** `BackgroundService`, `PeriodicTimer`, polling vs push.

## Component: the queue runner

1. **What is it?** The shared way to work through a queue that is a table.
2. **Why does it exist?** Both queues need the same guarantees.
3. **What problem does it solve?** Several API instances can run at once without doing anything twice, and a crash loses nothing.
4. **Which components does it talk to?** `IQueueSql` for claiming, and its subclasses for the real work.
5. **Which files implement it?** [QueueRunner.cs](../../backend/src/Nexus.Application/Common/QueueRunner.cs), [QueueSql.cs](../../backend/src/Nexus.Infrastructure/Messaging/QueueSql.cs), [QueuedWork.cs](../../backend/src/Nexus.Domain/Entities/QueuedWork.cs).
6. **What happens when it runs?** Claim, work and settlement are **one transaction**:

```mermaid
sequenceDiagram
    participant W as Worker
    participant Q as QueueRunner
    participant S as QueueSql
    participant D as PostgreSQL
    W->>Q: RunNextAsync
    Q->>D: BEGIN
    Q->>S: ClaimAsync
    S->>D: SELECT one row FOR UPDATE SKIP LOCKED
    alt nothing is waiting
        Q-->>W: false, the pass ends
    else row claimed
        Q->>Q: HandleAsync does the work
        alt success
            Q->>D: save work and settlement, COMMIT
        else failure
            Q->>D: ROLLBACK
            Q->>D: new transaction: Postpone
        end
        Q-->>W: true, try the next row
    end
```

7. **Analogy.** Several clerks at one tray. Each takes a sheet that nobody else is holding. If a clerk faints, the sheet falls back into the tray.
8. **What to learn next.** `FOR UPDATE SKIP LOCKED`, competing consumers, poison messages.

`FOR UPDATE` locks the row. `SKIP LOCKED` lets other instances pass over it instead of waiting. If an instance dies, PostgreSQL releases the lock.

**Failures.** Each failure doubles the waiting time. After 8 attempts the row is put aside with `failed_at`.

```mermaid
stateDiagram-v2
    [*] --> Waiting: saved with its cause
    Waiting --> Working: ClaimAsync
    Working --> Done: committed
    Working --> Waiting: Postpone
    Working --> GivenUp: 8th failure
    GivenUp --> Waiting: administrator presses retry
    Done --> [*]
```

| Queue | First wait | Given up after about | When done |
| --- | --- | --- | --- |
| `outbox_messages` | 10 seconds | 21 minutes | `processed_at` is set; deleted after 7 days |
| `automation_events` | 2 seconds | 4 minutes | Row is deleted |

People with `operations.manage` see failed work on the page "Failed work" and can start it again: [AdminController.cs](../../backend/src/Nexus.Api/Controllers/AdminController.cs), [FailedWork.cs](../../backend/src/Nexus.Application/Features/Operations/FailedWork.cs).

## Component: the transactional outbox

1. **What is it?** A **transactional outbox** is a table for messages. A message is saved *in the same transaction* as the change it reports, and sent later.
2. **Why does it exist?** "Save the ticket" and "tell others" are two actions. The program can crash between them.
3. **What problem does it solve?** Without it, a change could exist that nobody hears about, or a message about a change that was rolled back.
4. **Which components does it talk to?** The interceptor writes, the dispatcher reads, and consumers do the work.
5. **Which files implement it?** [TicketOutboxInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketOutboxInterceptor.cs), [OutboxMessage.cs](../../backend/src/Nexus.Domain/Entities/OutboxMessage.cs), [OutboxDispatcher.cs](../../backend/src/Nexus.Application/Features/Messaging/OutboxDispatcher.cs), [TicketEvent.cs](../../backend/src/Nexus.Application/Features/Messaging/TicketEvent.cs), [IOutboxConsumer.cs](../../backend/src/Nexus.Application/Interfaces/IOutboxConsumer.cs).
6. **What happens when it runs?** The interceptor adds a message for each new `TicketHistoryEntry`. The message holds *identifiers*, not text. The dispatcher asks each consumer `WantsToHear(type)`, runs the interested ones, and marks the message as delivered.
7. **Analogy.** You put the letter in the out-tray at the moment you sign the contract. The post goes later, but no contract is without its letter.
8. **What to learn next.** The dual-write problem, at-least-once delivery, idempotent consumers.

```mermaid
sequenceDiagram
    participant H as A handler
    participant I as TicketOutboxInterceptor
    participant D as PostgreSQL
    participant O as OutboxDispatcher
    participant A as TicketAuditConsumer
    participant N as TicketNotifier
    H->>I: SaveChangesAsync
    I->>D: change, history and message, one COMMIT
    Note over D,O: up to 5 seconds
    O->>D: claim the message
    O->>A: HandleAsync
    A->>D: audit entry, id = history id
    O->>N: HandleAsync
    N->>D: one notification per person
    O->>D: MarkDelivered, COMMIT
```

**Is a message handled exactly once?** Its *database effects* are, because consumers write in the same transaction that marks the message. In addition, both consumers are idempotent: the audit entry reuses the identifier of the history entry, and notifications have a unique index on event and person. A future consumer with outside effects, such as email, would need more care, as [0010-notifications.md](../../docs/adr/0010-notifications.md) explains.

A message that nobody wants is **not** treated as delivered. It throws `NoConsumerException` and ends up in the failed work. The order of messages is not guaranteed, because a postponed one is overtaken.

## Component: the SLA monitor

1. **What is it?** The job that notices deadlines that are close or have passed.
2. **Why does it exist?** Nothing else happens at the moment when a deadline passes.
3. **What problem does it solve?** It finds due targets through two small indexes, without reading all tickets.
4. **Which components does it talk to?** `IAutomationSql`, `SlaTracking`, and the tables for history and automation events.
5. **Which files implement it?** [SlaMonitor.cs](../../backend/src/Nexus.Application/Features/Automation/SlaMonitor.cs), [AutomationSql.cs](../../backend/src/Nexus.Infrastructure/Automation/AutomationSql.cs), [SlaTracking.cs](../../backend/src/Nexus.Domain/Entities/SlaTracking.cs).
6. **What happens when it runs?** It takes a shared lock on the SLA rules and claims up to 50 targets. For each it calls `BreachIfDue`, otherwise `WarnIfClose`, and writes a history entry and an automation event. The ticket itself is not changed.
7. **Analogy.** A kitchen timer that is checked every five seconds.
8. **What to learn next.** Advisory locks, partial indexes, batch processing.

The breach is recorded with the real deadline, not with the moment it was noticed.

## Component: the automation runner

1. **What is it?** It carries out workflow rules and escalations.
2. **Why does it exist?** Managers want "Critical tickets go to team X" without a programmer.
3. **What problem does it solve?** Rules run reliably after the save, and a broken rule cannot prevent a ticket from being created.
4. **Which components does it talk to?** `Ticket`, `TicketReferences`, `SlaTracker`.
5. **Which files implement it?** [AutomationRunner.cs](../../backend/src/Nexus.Application/Features/Automation/AutomationRunner.cs), [WorkflowRule.cs](../../backend/src/Nexus.Domain/Entities/WorkflowRule.cs), [TicketAutomationInterceptor.cs](../../backend/src/Nexus.Infrastructure/Messaging/TicketAutomationInterceptor.cs).
6. **What happens when it runs?** See the diagram.
7. **Analogy.** The sorting rules of an email program.
8. **What to learn next.** Rule engines, event-driven design, feedback loops.

```mermaid
flowchart TB
    A["Claim automation event"] --> B{"Ticket finished<br/>or deleted?"}
    B -->|yes| Z["Nothing to do"]
    B -->|no| C{"Kind of event"}
    C -->|TicketChanged| D["Rules in order of position<br/>BeginsToMatch and Matches"]
    C -->|"SlaApproaching, SlaBreached"| E["Escalations of the policy<br/>if the target is still open"]
    D --> F["Set team, person or priority<br/>actor is empty"]
    E --> F
    F --> G["History entry, internal"]
    G --> H["SlaTracker follows<br/>if the ticket changed"]
    H --> I["Delete event, COMMIT"]
    Z --> I
```

- **No endless loops.** The interceptor creates events only for changes by a *person*. A rule cannot start another rule.
- `BeginsToMatch` compares before and after, so a ticket that somebody moves by hand is not pulled back at the next edit.
- An escalation raises a priority and never lowers it.
- A team or person that can no longer be used does not cause an error. The history gets an `AutomationFailed` entry with the reason.

## Component: notifications

1. **What is it?** The consumer that decides who should hear about an event.
2. **Why does it exist?** People should not have to look for news.
3. **What problem does it solve?** The right people hear once, and never about something they may not see.
4. **Which components does it talk to?** The outbox, visibility rules (`StaffOf`, `ReadersIn`), preferences, `INotificationChannel`.
5. **Which files implement it?** [TicketNotifier.cs](../../backend/src/Nexus.Application/Features/Notifications/TicketNotifier.cs), [NotificationHandlers.cs](../../backend/src/Nexus.Application/Features/Notifications/NotificationHandlers.cs), in the browser [notification-centre.tsx](../../frontend/src/features/notifications/components/notification-centre.tsx) and [notification.options.ts](../../frontend/src/features/notifications/queries/notification.options.ts).
6. **What happens when it runs?** Ignore events older than a day, find the people concerned, remove the person who acted, keep only those who may see it, remove those who declined, and hand the rest to each channel.
7. **Analogy.** An assistant who knows whom each piece of news concerns, and who is not cleared for it.
8. **What to learn next.** Polling vs SignalR or server-sent events.

`NotificationChannel` has one value, `InApp`. The browser asks for the number of unread notifications every 60 seconds and when somebody returns to the tab. Together with the outbox, news can take a little over a minute.

## Component: clean-up

1. **What is it?** The job that deletes rows which have done their work.
2. **Why does it exist?** Queues and logs would grow without limit.
3. **What problem does it solve?** Small tables stay fast and disks do not fill.
4. **Which components does it talk to?** PostgreSQL only.
5. **Which files implement it?** [CleanupJob.cs](../../backend/src/Nexus.Infrastructure/Automation/CleanupJob.cs).
6. **What happens when it runs?** It deletes up to 1,000 rows per table at a time, until nothing is left.
7. **Analogy.** The cleaning crew at night.
8. **What to learn next.** Batch deletes, retention periods.

| Table | Deleted when (default) |
| --- | --- |
| `outbox_messages` | 7 days after delivery. Failed ones stay |
| `workflow_executions` | After 90 days, except the latest of each rule |
| `notifications` | After 90 days, read or not |
| `idempotency_records` | When expired (24 hours) |
| `refresh_tokens` | When the family has expired |

`ticket_history` and `audit_log` are never cleaned.

## The classes together

```mermaid
classDiagram
    class BackgroundService {
        <<abstract>>
    }
    class PollingWorker {
        <<abstract>>
        #ExecuteAsync(stoppingToken)
        #RunPassAsync(stoppingToken)
        #RunAsync(name, run, stoppingToken)
    }
    class QueueRunner~TWork~ {
        <<abstract>>
        +RunNextAsync()
        #HandleAsync(work, now)
        #OnGivenUp(work, now)
    }
    class IQueueSql {
        <<interface>>
        +ClaimAsync(now)
        +LockAsync(id)
        +Failed()
    }
    class IOutboxConsumer {
        <<interface>>
        +WantsToHear(type)
        +HandleAsync(message)
    }
    class INotificationChannel {
        <<interface>>
        +DeliverAsync()
    }
    BackgroundService <|-- PollingWorker
    PollingWorker <|-- AutomationWorker
    PollingWorker <|-- OutboxWorker
    PollingWorker <|-- CleanupWorker
    AutomationWorker ..> SlaMonitor
    AutomationWorker ..> AutomationRunner
    OutboxWorker ..> OutboxDispatcher
    CleanupWorker ..> CleanupJob
    QueueRunner <|-- AutomationRunner
    QueueRunner <|-- OutboxDispatcher
    QueueRunner --> IQueueSql
    IQueueSql <|.. QueueSql
    OutboxDispatcher --> IOutboxConsumer
    IOutboxConsumer <|.. TicketAuditConsumer
    IOutboxConsumer <|.. TicketNotifier
    TicketNotifier --> INotificationChannel
    INotificationChannel <|.. InAppChannel
```

## NOT IMPLEMENTED

- Email, SMS, Slack or webhooks. The interface for channels exists, with one implementation.
- A separate worker process. Workers share the resources of the API.
- Reminders at a time that a person chooses.
- Scheduled reports, automatic closing of tickets.
