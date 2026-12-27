# 04. Database

NEXUS uses PostgreSQL 17. All tables are in the schema `nexus`, not in `public`. The diagrams below were made from [NexusDbContextModelSnapshot.cs](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/NexusDbContextModelSnapshot.cs), the file in which EF Core records the current model. They were **not** read from a running database.

[← Backend](03-backend-architecture.md) · Next: [Authentication](05-authentication-and-authorization.md)

## Component: PostgreSQL and the EF Core model

1. **What is it?** A relational database: tables with rows, connected by keys.
2. **Why does it exist?** Everything that must not be lost is here. No other part is a source of truth.
3. **What problem does it solve?** Transactions ("all or nothing"), constraints that no program bug can get around, search, and safe work queues.
4. **Which components does it talk to?** Only the API process, through `NexusDbContext`.
5. **Which files implement it?** [NexusDbContext.cs](../../backend/src/Nexus.Infrastructure/Persistence/NexusDbContext.cs), one configuration file per area in [Configurations/](../../backend/src/Nexus.Infrastructure/Persistence/Configurations/), eight migrations in [Migrations/](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/).
6. **What happens when it runs?** Migrations create the schema (`--migrate`). Each request opens a connection from a pool and runs its queries.
7. **Analogy.** The land registry: whatever people say, what is written there counts.
8. **What to learn next.** Primary and foreign keys, normal forms, transactions, indexes, `EXPLAIN`.

## Words you need

| Word | Meaning |
| --- | --- |
| **Primary key (PK)** | Identifies one row. Most are UUIDs of version 7, made in [Entity.cs](../../backend/src/Nexus.Domain/Common/Entity.cs). They grow with time, which is good for indexes |
| **Foreign key (FK)** | A column that must match a row in another table |
| **Unique index (UQ)** | No two rows may have the same value |
| **Check constraint** | A condition for the row. Enums are stored as text, and a check lists the permitted words |
| **Partial index** | An index that holds only some rows, for example only tickets that are not deleted |
| **`jsonb`** | A column that holds a JSON document |

The diagrams show the important columns, not all of them, and leave out most links to `organizations`, which nearly every top-level table has.

`version` columns belong to optimistic concurrency, explained in [Request lifecycle](06-api-request-lifecycle.md#optimistic-concurrency).

## 1. Organisation and people

```mermaid
erDiagram
    organizations ||--o{ departments : has
    organizations ||--o{ users : has
    departments ||--o{ teams : has
    teams ||--o{ team_members : lists
    users ||--o{ team_members : "is in"
    users ||--o{ user_roles : has
    roles ||--o{ user_roles : "given as"
    roles ||--o{ role_permissions : grants
    users ||--o{ refresh_tokens : "signed in with"

    organizations {
        uuid id PK
        varchar name
        varchar slug UK
        varchar time_zone_id
        int version
    }
    departments {
        uuid id PK
        uuid organization_id FK
        varchar key "unique in organisation"
        varchar name "unique in organisation"
        boolean is_active
        int version
    }
    teams {
        uuid id PK
        uuid department_id FK
        varchar name "unique in department"
        boolean is_active
        int version
    }
    team_members {
        uuid team_id PK, FK
        uuid user_id PK, FK
    }
    users {
        uuid id PK
        uuid organization_id FK
        varchar normalized_email UK
        varchar display_name
        text password_hash
        text security_stamp
        boolean is_active
        int access_failed_count
        timestamptz lockout_end
        int version
    }
    roles {
        uuid id PK
        varchar normalized_name UK
        int version
    }
    user_roles {
        uuid user_id PK, FK
        uuid role_id PK, FK
    }
    role_permissions {
        uuid role_id PK, FK
        varchar permission PK
    }
    refresh_tokens {
        uuid id PK
        uuid user_id FK
        uuid family_id
        bytea token_hash UK
        timestamptz expires_at
        timestamptz family_expires_at
        timestamptz used_at
        uuid replaced_by_id
        timestamptz revoked_at
    }
```

- **There is no column that puts a user in a department.** Membership in a team does that, because a team belongs to a department ([0007-department-membership.md](../../docs/adr/0007-department-membership.md)).
- `users`, `roles` and `user_roles` come from ASP.NET Core Identity, with NEXUS columns added. Identity's tables for claims, external logins and tokens are switched off in `OnModelCreating`.
- `roles` has no organisation: roles count for the whole installation.
- `refresh_tokens.replaced_by_id` has no foreign key.

## 2. The ticket

```mermaid
erDiagram
    departments ||--o{ tickets : handles
    teams |o--o{ tickets : "assigned to"
    departments ||--o{ ticket_categories : has
    ticket_categories |o--o{ tickets : classifies
    users ||--o{ tickets : requests
    users |o--o{ tickets : "works on"
    tickets ||--o{ ticket_tags : has
    tags ||--o{ ticket_tags : "used in"

    tickets {
        uuid id PK
        bigint number UK "from sequence ticket_numbers"
        uuid organization_id FK
        uuid department_id FK
        uuid team_id FK "optional"
        uuid category_id FK "optional"
        uuid requester_id FK
        uuid assignee_id FK "optional"
        varchar subject
        varchar description
        varchar status "check"
        varchar priority "check"
        timestamptz due_at
        timestamptz resolved_at
        timestamptz closed_at
        timestamptz deleted_at "soft delete"
        tsvector search_vector "computed"
        int version "concurrency token"
    }
    ticket_categories {
        uuid id PK
        uuid department_id FK
        varchar name "unique in department"
        boolean is_active
        int version
    }
    tags {
        uuid id PK
        uuid organization_id FK
        varchar name "unique in organisation"
    }
    ticket_tags {
        uuid ticket_id PK, FK
        uuid tag_id PK, FK
    }
```

**Soft delete** means that `deleted_at` is set and the row stays. `VisibleTo` in [TicketAccess.cs](../../backend/src/Nexus.Application/Features/Tickets/TicketAccess.cs) leaves such tickets out.

## 3. What belongs to a ticket

**What people wrote and did:**

```mermaid
erDiagram
    tickets ||--o{ ticket_history : records
    tickets ||--o{ ticket_comments : has
    tickets ||--o{ ticket_attachments : has
    ticket_comments |o--o{ ticket_attachments : carries

    ticket_history {
        uuid id PK
        uuid ticket_id FK
        uuid actor_id FK "empty means NEXUS itself"
        varchar action "check"
        jsonb changes
        boolean is_internal
        timestamptz occurred_at
    }
    ticket_comments {
        uuid id PK
        uuid ticket_id FK
        uuid author_id FK
        varchar body
        boolean is_internal
    }
    ticket_attachments {
        uuid id PK
        uuid ticket_id FK
        uuid comment_id FK "optional"
        uuid uploaded_by_id FK
        varchar storage_key UK "name of the file on disk"
        varchar content_type
        bigint size_bytes
        boolean is_internal
    }
```

**Who is involved, and links:**

```mermaid
erDiagram
    tickets ||--o{ ticket_assignments : "was given to"
    tickets ||--o{ ticket_watchers : "watched by"
    tickets ||--o{ related_tickets : "linked with"
    ticket_history ||--o{ ticket_mentions : names

    ticket_mentions {
        uuid event_id PK, FK "ticket_history"
        uuid user_id PK, FK
    }
    ticket_assignments {
        uuid id PK
        uuid ticket_id FK
        uuid assignee_id FK
        timestamptz started_at
        timestamptz ended_at "empty while current"
    }
    ticket_watchers {
        uuid ticket_id PK, FK
        uuid user_id PK, FK
    }
    related_tickets {
        uuid ticket_id PK, FK
        uuid related_ticket_id PK, FK
    }
```

The check `ck_related_tickets_order` keeps each pair in one order only, so a link cannot be stored twice in opposite directions. The contents of attachments are **not** in the database, only their description.

## 4. SLA and workflow rules

An **SLA** (Service Level Agreement) is a promise, for example "first answer within four working hours".

**SLA:**

```mermaid
erDiagram
    business_hours ||--o{ business_holidays : closes
    business_hours ||--o{ sla_policies : measures
    departments |o--o{ sla_policies : "own policy"
    sla_policies ||--o{ sla_targets : promises
    sla_policies ||--o{ escalation_rules : reacts
    tickets ||--o{ sla_tracking : "measured by"
    business_hours |o--o{ sla_tracking : "counted in"

    business_holidays {
        uuid id PK
        uuid business_hours_id FK
        date date "unique in these hours"
    }
    sla_policies {
        uuid id PK
        uuid department_id FK "empty means general"
        uuid business_hours_id FK
        int warning_percent
        int version
    }
    sla_targets {
        uuid policy_id PK, FK
        varchar priority PK
        int first_response_minutes
        int resolution_minutes
    }
    escalation_rules {
        uuid id PK
        uuid policy_id FK
        varchar trigger
        varchar kind
        varchar priority
        uuid team_id FK
    }
    sla_tracking {
        uuid ticket_id PK, FK
        varchar kind PK "FirstResponse or Resolution"
        interval target
        interval consumed
        timestamptz due_at
        timestamptz warn_at
        timestamptz breached_at
        timestamptz completed_at
    }
    business_hours {
        uuid id PK
        uuid organization_id FK
        jsonb periods
        int version
    }
```

**Workflow rules and automation:**

```mermaid
erDiagram
    workflow_rules ||--o{ workflow_executions : ran
    tickets ||--o{ workflow_executions : "changed by"
    tickets ||--o{ automation_events : "waits for"

    workflow_rules {
        uuid id PK
        int position
        jsonb priorities
        uuid department_id FK
        uuid category_id FK
        uuid team_id FK
        uuid assignee_id FK
        boolean is_active
    }
    workflow_executions {
        uuid id PK
        uuid event_id "unique with rule_id"
        uuid rule_id FK
        varchar outcome
    }
    automation_events {
        uuid id PK
        uuid ticket_id FK
        varchar kind
        jsonb before
        jsonb after
        int attempts
        timestamptz next_attempt_at
        timestamptz failed_at
    }
```

`sla_tracking` is separate from `tickets` on purpose: counting time must not raise the ticket's `version`, or people editing a ticket would get conflicts for no visible reason.

## 5. Notifications, knowledge, personal data

```mermaid
erDiagram
    users ||--o{ notifications : receives
    tickets ||--o{ notifications : about
    ticket_history ||--o{ notifications : "caused by"
    users ||--o{ notification_preferences : chooses
    users ||--o{ saved_views : saves
    users ||--o{ articles : writes
    departments |o--o{ articles : "belongs to"
    ticket_categories |o--o{ articles : "filed under"

    notifications {
        uuid id PK
        uuid user_id FK
        uuid ticket_id FK
        uuid event_id FK "unique with user_id"
        varchar kind
        timestamptz read_at
    }
    notification_preferences {
        uuid user_id PK, FK
        varchar channel PK
        varchar kind PK
        boolean is_enabled
    }
    saved_views {
        uuid id PK
        uuid user_id FK
        varchar name "unique for the user"
        jsonb filter
        varchar sort
    }
    articles {
        uuid id PK
        uuid author_id FK
        varchar state "Draft or Published"
        varchar title
        varchar body
        timestamptz published_at
        tsvector search_vector "computed"
        int version
    }
```

## 6. Technical tables

```mermaid
erDiagram
    users ||--o{ idempotency_records : "sent with key"

    outbox_messages {
        uuid id PK
        varchar type
        jsonb payload
        timestamptz occurred_at
        timestamptz next_attempt_at
        int attempts
        timestamptz processed_at
        timestamptz failed_at
        varchar last_error
    }
    audit_log {
        uuid id PK
        uuid organization_id "no foreign key"
        uuid actor_id "no foreign key"
        varchar action
        varchar entity_type
        uuid entity_id "no foreign key"
        jsonb changes
        timestamptz occurred_at
    }
    idempotency_records {
        uuid user_id PK, FK
        varchar key PK
        bytea request_hash
        jsonb response_body
        timestamptz expires_at
    }
```

- `outbox_messages` and `audit_log` have **no foreign keys**: a queue and a record of the past should not depend on whether the thing still exists.
- `audit_log` is *append only*. A trigger, created in [20261227043410_AddAuditLogAndRetries.cs](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/20261227043410_AddAuditLogAndRetries.cs), refuses updates and deletions. The owner of the database could still remove the trigger.

## What happens when a row is deleted

| Rule | Used for | Example |
| --- | --- | --- |
| `Restrict` | Business data. The database refuses to delete a row that is still referred to | A department with tickets |
| `Cascade` | Rows that mean nothing without their parent | `ticket_watchers`, `refresh_tokens`, `sla_targets` |
| `SetNull` | One case | `sla_tracking.business_hours_id` |

## Important indexes

An **index** is like the index of a book: it finds rows without reading the whole table, and has to be updated on each write.

| Index | Serves | Note |
| --- | --- | --- |
| `ix_tickets_organization_id_department_id_status_created_at` | The list inside a department | Only tickets that are not deleted |
| `ix_tickets_requester_id_updated_at` | "My tickets" | same |
| `ix_tickets_assignee_id_status` | "My work" | same |
| `ix_tickets_open` | Queues | Only open tickets |
| `ix_tickets_search_vector` | Text search | GIN index over a computed `tsvector` ([TextSearch.cs](../../backend/src/Nexus.Infrastructure/Persistence/TextSearch.cs)) |
| `ix_sla_tracking_due`, `ix_sla_tracking_warn` | `SlaMonitor`, every few seconds | Only targets that are still open |
| `ix_outbox_messages_next_attempt_at` | `OutboxDispatcher` | Only messages that are waiting |
| `ix_notifications_unread` | The number on the bell | Only unread rows |
| `ix_notifications_event_id_user_id` | "Never notify twice" | Unique |
| `ix_workflow_executions_event_id_rule_id` | "Never run a rule twice for one event" | Unique |

## Migrations

A **migration** is a C# file that changes the schema step by step. NEXUS has eight, from [20261226111431_InitialFoundation.cs](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/20261226111431_InitialFoundation.cs) to [20261227071637_AddKnowledgeBase.cs](../../backend/src/Nexus.Infrastructure/Persistence/Migrations/20261227071637_AddKnowledgeBase.cs). They run only with `--migrate`, which `TryRunDatabaseCommandAsync` handles in [WebApplicationExtensions.cs](../../backend/src/Nexus.Api/Extensions/WebApplicationExtensions.cs). Starting data and demonstration data come from [DatabaseSeeder.cs](../../backend/src/Nexus.Infrastructure/Persistence/DatabaseSeeder.cs) and [DemoDataSeeder.cs](../../backend/src/Nexus.Infrastructure/Persistence/DemoDataSeeder.cs) with `--seed`.

## UNKNOWN

- Whether an existing database matches the snapshot. That can only be checked against that database.
- How large the tables are in real use. [performance.md](../../docs/performance.md) describes measurements with 100,000 generated tickets.
