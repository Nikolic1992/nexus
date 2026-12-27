# 0009. SLA tracking and automation

**Status:** accepted and implemented, December 2026. Phase 7 added trying again, the clean-up and a faster recalculation.

## Context

NEXUS measures how fast tickets are answered and resolved, escalates what is late, and runs workflow rules. Background jobs do this in every API instance, while people edit the same tickets. Each breach, escalation and rule has to happen once, also when an instance dies halfway.

## Decisions

**Targets live beside the ticket, not on it.** `sla_tracking` has one row for each ticket and target. Counting time never touches the ticket's `version` or `updated_at`, so it cannot give a 409 to somebody who is editing.

**The deadline is stored, the state is not.** `due_at` is worked out when a target starts, resumes or gets a new policy. Whether a target is on track, at risk or breached follows from comparing it with the clock. Lists and figures are therefore right even while the job is late or switched off. The job only announces what has happened.

**Event and effect share one transaction.** A change that rules may care about, a warning and a breach each leave a row in `automation_events`, in the transaction of their cause. The runner locks one row with `FOR UPDATE SKIP LOCKED`, does the work, and deletes the row in the same transaction. There is no moment in which an event is gone and its effect missing, or the other way round.

**A claim is a row lock, so it needs no expiry time of its own.** PostgreSQL releases it when the transaction ends or the connection breaks. For a machine that vanishes without closing its connection, `idle_in_transaction_session_timeout` ends the transaction after 60 seconds.

**People come first.** The runner checks the ticket's version when it saves. If somebody saved at that moment, its transaction is rolled back and tried again after 2 seconds, then 4, 8 and so on. After 8 attempts the event stays with `failed_at`, the ticket's activity says so internally, the log has an error, and an administrator finds it under failed work and can have it tried again. Somebody who saves just after the runner gets the usual 409 with an explanation.

**Rules cannot set each other off.** Only what a person does creates an event for rules. All rules for an event are chosen before the first one runs. A rule runs when its conditions *begin* to hold, not on every later edit.

**A broken rule is visible and harmless.** Rules run after the ticket is saved, so they cannot prevent its creation. One that names a deactivated team, person or category changes nothing. It is recorded as failed, with the reason, in its list of runs and internally on the ticket. The rule itself shows the problem as well.

**The system is an author without a user.** `ticket_history.actor_id` is null for what NEXUS did by itself, and the interface writes "NEXUS". A pretend user would appear in lists of people, need a password and count in reports.

**Changing a policy, its hours or the time zone changes open tickets at once**, in one transaction. Ticket changes hold an advisory lock in shared mode, such a change holds it exclusively, so no ticket is measured by half of a policy. Locks are always taken in the order rules, tracking, ticket.

The recalculation writes all targets with a few statements for 5,000 rows each, not with one `UPDATE` for each target. With 60,000 open tickets it takes 2 to 3 seconds ([measurements](../performance.md#changing-a-policy)). Everybody who saves a ticket meanwhile waits for it, for up to 20 seconds. After that they get 503 `server.busy`, nothing is saved, and the same request can be repeated.

**Existing tickets are measured from the moment a policy first covers them.** The migration creates no targets. Counting from the day a ticket was opened would have marked most old tickets as breached at once, against targets nobody knew then.

## What requesters see

Nothing about targets, warnings, breaches, escalations or the names of rules: not on the ticket, in its activity, in lists, filters, exports or figures. The same applies to staff who see a ticket without working in its department. They do see what changed, such as a new team or priority, with NEXUS as the author, because they would see the same change by a person.

Targets are an internal agreement. A requester who should have a promise gets the due date.

## Consequences

- Polling every 5 seconds costs a few indexed queries for each instance: one for each queue, and two for deadlines. A rule or a breach is noticed that much later.
- With `Automation:Enabled` off in every instance, events queue up and are dealt with when it is on again. Deadlines and lists keep working.
- Somebody who resolves a ticket late, before the job has noticed, still leaves a breach on record. It is not escalated, because nothing is left to do.
- Rows of `workflow_executions` are deleted after 90 days, except the latest of each rule ([ADR 0006](0006-outbox-and-idempotency.md#clean-up)).
- The outbox receives an event for every entry in the history, those of automation included. Both queues share their code, but not their table: automation has to see the state before a change, and must not wait behind deliveries. Approaching and missed deadlines notify people from the outbox ([ADR 0010](0010-notifications.md)).

## Alternatives

| Alternative | Why not |
| --- | --- |
| A job library such as Hangfire or Quartz | Its own tables and claims, outside the ticket's transaction. The work would have to be made repeatable all the same |
| A lease with an expiry time | A slow worker can lose its lease and still finish, which needs another check |
| Running rules while the ticket is saved | A broken rule would block people, and a slow one would delay them |
