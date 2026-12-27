# Performance

Measured on 27 December 2026 with 100,000 tickets, before and after the work of Phase 7. [Notifications, administration and reports](#notifications-administration-and-reports) followed with Phase 8.

**Both time targets are met** for one request at a time: every list, search and ticket stays under 200 ms at the 95th percentile, and every dashboard report under 500 ms without a cache. Before, sorting by SLA deadline, the SLA filter and the dashboard summary missed them.

## Results

Milliseconds, median / 95th percentile, 60 requests for each role. Each value is the highest among administrator, manager and agent. Requesters see few tickets and stay under 20 ms everywhere.

| Request | Target (p95) | Before | After |
| --- | --: | --: | --: |
| List, default order | 200 | 34 / 37 | 34 / 39 |
| List, by priority | 200 | 96 / 159 | 84 / 172 |
| List, by SLA deadline | 200 | **704 / 748** | 89 / 166 |
| List, breached SLA | 200 | **116 / 223** | 24 / 25 |
| List, SLA at risk or on track | 200 | 142 / 179 | 18 / 20 |
| List, overdue | 200 | 49 / 149 | 9 / 11 |
| List, one tag | 200 | 63 / 70 | 47 / 159 |
| Search, frequent word | 200 | 26 / 32 | 22 / 24 |
| Ticket | 200 | 41 / 46 | 5 / 6 |
| Queues | 200 | 47 / 142 | 7 / 8 |
| Dashboard, summary of 30 days | 500 | **419 / 585** | 100 / 202 |
| Dashboard, summary of a year | 500 | **594 / 737** | 258 / 445 |
| Dashboard, breakdowns of a year | 500 | 47 / 140 | 37 / 140 |
| Dashboard, performance of a year | 500 | 112 / 179 | 56 / 60 |
| Dashboard, recent activity | 500 | 313 / 364 | 225 / 262 |
| Open a ticket | | 40 / 61 | 11 / 18 |
| Change a status | | 39 / 56 | 11 / 14 |
| Reply | | 6 / 8 | 6 / 7 |

Bold values missed their target. Differences of a few milliseconds between two runs are noise.

**Under load.** Eight clients that never pause, with a mixture of lists, searches and dashboard requests, three runs of 20 seconds:

| | Before | After |
| --- | --: | --: |
| Requests a second | 67 to 69 | 114 |
| Median | 44 ms | 20 ms |
| 95th percentile | 528 ms | 352 to 398 ms |
| Slowest | 1,051 ms | 868 ms |

The targets are for one request at a time and do not hold here. One of nine requests is the dashboard's recent activity, the slowest of all by itself.

Some medians are far below their 95th percentile. Every affected query reads much of a table, which PostgreSQL divides among several processes. Starting those on Windows is the likely reason, but that is not proven. Just-in-time compilation, the usual suspect, is not available on this server.

## Notifications, administration and reports

Added with Phase 8 and measured in the same way, 30 to 60 requests for each role that may ask. The database additionally held 5,000 people without tickets and 81,500 notifications. The older requests were measured again and stayed within their targets.

| Request | Target (p95) | Median / p95 |
| --- | --: | --: |
| Number of unread notifications | 200 | 4 / 5 |
| Notifications, also with 5,000 that are no longer visible | 200 | 8 / 9 |
| Requesters, latest request first | 200 | 77 / 170 |
| Requesters, by open tickets | 200 | 72 / 175 |
| Requesters, search | 200 | 72 / 176 |
| Users | 200 | 6 / 7 |
| Users, search | 200 | 9 / 10 |
| Consequences of deactivating somebody | 200 | 4 / 5 |
| Departments; teams | 200 | 4 / 5 |
| Categories | 200 | 17 / 18 |
| Roles | 200 | 6 / 8 |
| Colleagues to mention | 200 | 14 / 16 |
| Audit log | 200 | 58 / 143 |
| Report of a year by department | 500 | 175 / 311 |
| Report of a year by team | 500 | 204 / 321 |
| Report of a year by category | 500 | 186 / 328 |
| Report of a year, agents | 500 | 60 / 63 |
| Report of a year, trends | 500 | 209 / 296 |

The list of requesters is close to its target, because it counts the tickets of everybody each time. Its search first took 6 seconds: PostgreSQL expected one person to match and counted all tickets again for each of a hundred. The people are now looked up first, in a statement of their own.

## What changed

- **Open targets are read from an index of their own.** Of 200,066 rows in `sla_tracking`, 6,707 are open. The list joins only those, once, instead of looking up the targets of each ticket.
- **The summary reads each table once** for the chosen period and the one before it.
- **Related tickets** are found through two indexes instead of one condition with "or", which had to read the whole table. That was most of the time for one ticket.
- **An index of open tickets** serves queues and figures about the present.
- **The search for missed deadlines** is two statements. One statement with "or" read all of `sla_tracking` every five seconds, 27 to 37 ms with 60,000 open tickets. Now each uses its index and takes 2 to 5 ms.

## Background work

| Work | Measured |
| --- | --- |
| Delivering 10,000 waiting events | 20 seconds, about 500 a second, by one instance |
| Removing 500,000 delivered events | 4 seconds in 500 batches |
| Claiming an event with 20,000 waiting | 0.1 to 0.2 ms |

## Changing a policy

A changed policy or changed business hours recalculate every open ticket in one transaction, and everybody who saves a ticket meanwhile waits ([ADR 0009](adr/0009-sla-tracking-and-automation.md)). Measured with 60,000 open tickets, ten times as many as in the tables above, while six people kept opening tickets:

| | Before | After |
| --- | --: | --: |
| Changing a policy | 2.8 to 4.4 s | 1.6 to 3.1 s |
| Changing business hours | 4.6 to 4.7 s | 2.0 to 3.0 s |
| Opening a ticket meanwhile, median | 115 to 122 ms | 21 to 25 ms |
| Opening a ticket meanwhile, p95 | up to 4.5 s | 1.7 to 2.9 s |

Nobody got an error in either version. Before, however, the wait was limited to 5 seconds and nearly used up. When the lock was held for longer, saving failed with a 500 after 24 seconds. Now a request waits up to 20 seconds and then gets a 503 that says what to do.

## Indexes

Each index in [Database design](database.md#indexes-for-tickets) was confirmed with `EXPLAIN (ANALYZE, BUFFERS)`, and the counters of `pg_stat_user_indexes` were read after a complete run.

| Index | Decision |
| --- | --- |
| Unassigned queue, `(department_id, priority, created_at)` | **Removed.** Never used: `(assignee_id, status)` finds tickets without an assignee as well |
| Open tickets, `(department_id, team_id)` | **Added** |
| Open targets, `(ticket_id, due_at)` | **Added** |
| Several others without a single use | Kept. They enforce uniqueness, or let a deletion check its foreign keys without reading a whole table |

### What was tried and left out

An index on `ticket_history (occurred_at DESC, id DESC)` brought the recent activity of an administrator from 234 to 2 ms. The same report for a requester with few tickets went from 5 to 540 ms, because PostgreSQL then walked through the history of everybody else in search of theirs. The report is within its target without the index, but it slows down as the history grows.

## Conditions

| | |
| --- | --- |
| Machine | Laptop, Intel Core i7-12850HX (16 cores), 64 GB of memory, NVMe disk, Windows 11, balanced power plan |
| Database | PostgreSQL 17.7 with default settings (`shared_buffers` 128 MB, `work_mem` 4 MB), on the same machine |
| API | Release build, one instance, background jobs off while measuring requests |
| Times | From sending the request to the end of the answer, on the same machine. That includes HTTP, so the server's own time is a little lower |
| Dashboard | Every request asks for other days, so none is answered from the cache |

The data imitates two years of a company with 440 people. For Phase 8 the generator adds 5,000 accounts that never asked for anything and 90 days of notifications:

| Rows | Number | Rows | Number |
| --- | --: | --- | --: |
| Tickets | 100,033 | SLA targets | 200,066 |
| … closed or resolved | 94 % | Assignments | 85,016 |
| History entries | 845,575 | Tags on tickets | 78,007 |
| Audit log (after only) | 845,575 | Sessions | 44,000 |
| Comments and notes | 370,911 | Outbox messages | 26,980 |
| Notifications (Phase 8) | 81,500 | People (Phase 8) | 5,453 |

A hosted database with a network in between will be slower, and one with more memory for PostgreSQL faster. The measurements say how the queries grow, not what a particular server will do.

## Measuring again

The generator refuses every database whose name does not begin with `nexus_perf`, and one that is already full. It takes about a minute. Replace the connection string with your own, and use a Release build.

```bash
createdb nexus_perf_100k
export ConnectionStrings__Database="Host=127.0.0.1;Database=nexus_perf_100k;Username=nexus;Password=…"
dotnet run -c Release --project backend/src/Nexus.Api -- --migrate --seed
psql -d nexus_perf_100k -v tickets=100000 -f scripts/performance/generate.sql

export Automation__Enabled=false RateLimiting__SubmissionsPerMinute=100000 ASPNETCORE_URLS=http://localhost:5081
dotnet run -c Release --no-launch-profile --project backend/src/Nexus.Api

# In another terminal, with nothing else running. The header of the script describes the other modes.
DEMO_PASSWORD=… node scripts/performance/measure.mjs http://localhost:5081 read 60

dropdb nexus_perf_100k
```
