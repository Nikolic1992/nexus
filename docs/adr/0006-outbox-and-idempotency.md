# 0006. Transactional outbox and same-transaction idempotency

**Status:** accepted, December 2026. The writes are implemented. Dispatch follows in Phase 7.

## Outbox

Saving a ticket and then sending a notification can fail between the two steps. Instead, the event is inserted into `outbox_message` in the ticket's own transaction, and a `BackgroundService` delivers it afterwards.

- An EF Core interceptor adds the message whenever a ticket history entry is saved. A command that records its history cannot forget the event.
- The message holds identifiers, never ticket text. Consumers read the ticket with the access rules of whoever they act for.
- Workers claim rows with `FOR UPDATE SKIP LOCKED`, so several instances share the work without a coordinator.
- Failures back off exponentially. After 8 attempts a message is marked failed, logged as an error and kept for inspection.
- Delivery is **at least once**. A crash after the work but before the acknowledgement repeats the message, so consumers must be idempotent. Notifications have a unique index on event and user.

A message broker would add a system to operate without removing the need for the outbox.

## Idempotency

The client sends an `Idempotency-Key` when it creates a ticket or comment. The record, keyed by user and key, is inserted **in the same transaction** as the work:

1. The first request inserts the record, does the work, stores the response and commits.
2. A simultaneous duplicate waits on the primary key until the first commits, then returns the stored response.
3. If the first rolls back, its record disappears too, and the duplicate runs normally.

The spec asks for a processing status. With this design no other request can ever see an unfinished record, so the column would always hold the same value. It would become necessary only if the work called an external service inside the request, which the outbox avoids.

A different body under the same key returns 422. Records expire after 24 hours.

**Consequence:** a duplicate holds a database connection while it waits. A lock timeout of a few seconds limits that and returns 409, so the client can retry.
