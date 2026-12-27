# 0006. Transactional outbox and same-transaction idempotency

**Status:** accepted and implemented, December 2026. The writes came with Phase 3, delivery with Phase 7.

## Outbox

Saving a ticket and then telling somebody can fail between the two steps. Instead, the event is inserted into `outbox_messages` in the ticket's own transaction, and a background job delivers it afterwards.

- An EF Core interceptor adds the message whenever a ticket history entry is saved. A command that records its history cannot forget the event.
- The message holds identifiers, never ticket text. Consumers read the history entry with the access rules of whoever they act for.
- `OutboxDispatcher` claims one message at a time with `FOR UPDATE SKIP LOCKED`, so several instances share the work without a coordinator. It shares this code with the queue for rules and escalations: `QueuedWork`, `QueueRunner` and `QueueSql` ([ADR 0009](0009-sla-tracking-and-automation.md)).
- A failure is tried again after 10 seconds, then 20, 40 and so on. After 8 attempts, about 20 minutes, the message is put aside: it stays in the table, is logged as an error and appears under failed work, where an administrator can have it tried again.
- Messages come roughly in the order of their events. One that failed is overtaken by those after it.

A message broker would add a system to operate without removing the need for the outbox.

### What it delivers to

| Consumer | Job |
| --- | --- |
| `TicketAuditConsumer` | Copies what happened to tickets into the audit log |
| `TicketNotifier` | Tells the people concerned ([ADR 0010](0010-notifications.md)) |

A message of a type that no consumer wants is never marked as delivered. It fails like any other and ends up under failed work, because "delivered to nobody" would hide a lost event.

A consumer implements `IOutboxConsumer` and is registered in `AddApplication`. For events about tickets, `TicketEvent.Read` gives:

| Field | Meaning |
| --- | --- |
| `actorId` | Null for what NEXUS did by itself |
| `isInternal` | Only for people who work in the ticket's department. A requester must not learn of the event, not even that there was one |
| `isPast` | The event is older than notifications. Record it, but tell nobody |

### What is guaranteed

Consumers run in the transaction that marks the message as delivered.

- **What a consumer writes to the database happens once.** It commits together with the mark or not at all. A crash in between leaves neither.
- **What it does outside the database happens at least once.** An email that was sent before a crash is sent again, so such a consumer has to recognise the message by its identifier.
- When one consumer fails, the message goes to all of them again. The rolled-back transaction took the database work of the others with it.
- Consumers protect themselves all the same: an audit entry has the identifier of its history entry, and notifications have a unique index on event and user.

A message that ends the whole process each time never reaches the line that counts the attempt, so it is tried without limit. The others are still delivered, by the next instance or after the next start. Nothing here can cause that today.

## Audit log

`audit_log` holds who did what to what, when, and the values before and after.

- **Tickets** arrive through the outbox a few seconds later. The history entry, written with the change, remains the original.
- **Administrative actions** and changes to accounts are written directly, in the transaction of the action (`AuditTrail`).
- Every caller lists the fields it records. Copying whole entities would one day copy a password hash. A changed description is noted without its text.
- **It can only be added to.** A trigger refuses `UPDATE`, `DELETE` and `TRUNCATE`, whoever sends them. The owner of the table could still remove the trigger, so an installation that must resist its own database administrator needs a copy elsewhere.
- Reading it takes the permission `audit.read` and a role that sees the whole organisation, because it speaks of every ticket and its internal events.

## Idempotency

The client sends an `Idempotency-Key` when it creates a ticket or comment. The record, keyed by user and key, is inserted **in the same transaction** as the work:

1. The first request inserts the record, does the work, stores the response and commits.
2. A simultaneous duplicate waits on the primary key until the first commits, then returns the stored response.
3. If the first rolls back, its record disappears too, and the duplicate runs normally.

The spec asks for a processing status. With this design no other request can ever see an unfinished record, so the column would always hold the same value. It would become necessary only if the work called an external service inside the request, which the outbox avoids.

A different body under the same key returns 422. Records expire after 24 hours, and the clean-up removes them.

**Consequence:** a duplicate holds a database connection while it waits. A lock timeout of a few seconds limits that and returns 409, so the client can retry.

## Clean-up

`CleanupJob` runs at the start and then every hour in every instance. It deletes at most 1,000 rows at a time from each table, each batch in its own transaction, and skips rows that are locked. Locks are short, and instances do not wait for each other.

| Rows | Removed |
| --- | --- |
| Delivered messages | After 7 days |
| Runs of workflow rules | After 90 days, except the latest of each rule |
| Notifications, read or not | After 90 days |
| Idempotency records | Once expired |
| Refresh tokens | At the absolute end of their session. Until then, recognising a replay needs them ([ADR 0004](0004-browser-token-strategy.md)) |

Messages that are waiting or were given up stay. Ticket history and the audit log are never deleted.
