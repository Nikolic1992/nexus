# Roadmap, risks and spec conflicts

## Phases

| # | Delivers | Done when |
| --- | --- | --- |
| 0 ✅ | Architecture and decisions | Documents in this folder |
| 1 ✅ | Running foundation | Both apps build, run and pass tests against real PostgreSQL and Redis |
| 2 ✅ | Accounts, sessions, permissions, **rate limits on sign-in** | Tests show that a replayed refresh token revokes its family and that missing permissions return 403 |
| 3 ✅ | Tickets, **including version checks, idempotency, history and outbox writes** | Tests cover concurrent edits, duplicate creates and every status transition |
| 4 ✅ | Dashboard | Every number matches a query over seeded data; users see only their scope |
| 5 ✅ | Shared table, bulk actions, saved views, CSV | Export equals the filtered list, streams, and escapes formulas |
| 6 ✅ | SLA and workflow engine | Tests cover weekends, holidays, daylight saving changes and pauses; two instances never do anything twice |
| 7 ✅ | Outbox dispatcher, audit log, clean-up, caching, query tuning | Targets [measured](performance.md) on 100,000 tickets; tests cover crashes, broken messages, two instances and a cache outage |
| 8 ✅ | Notifications, administration of people, roles, departments, teams and categories, reports | A retried event never notifies twice; nobody can give more access than they hold, tested for every role; a changed role applies with the next request |
| 8b ✅ | Knowledge Base | Tests cover what each role can do; a draft never reaches a reader; text that tries to run scripts is shown as text in a real browser; suggestions never hold up a ticket |
| 9 ✅ | Security, accessibility and performance review; CI | Every endpoint tested with every role; every page checked with axe in both themes; the content security policy works in the built app; a fresh copy runs by following only the README |

**One change to the original order.** The spec puts concurrency, idempotency, audit and outbox in Phase 7. Each affects the ticket table and every ticket command, so adding them later would mean rewriting Phase 3. They are built with the first ticket command instead. Phase 7 added the dispatcher, the audit log, measurement and tuning.

## Where the spec conflicts with itself or with current tools

| Conflict | Resolution |
| --- | --- |
| The sidebar lists a Knowledge Base, but no entity, endpoint or phase covers it | A phase of its own, 8b: simple help articles ([ADR 0012](adr/0012-knowledge-base.md)) |
| `Role` and `UserRole` entities, but ASP.NET Core Identity already has them | Use Identity's tables |
| The suggested tree has `Repositories/`, but the principles warn against generic ones | No repositories ([ADR 0001](adr/0001-modular-monolith.md)) |
| `prefetchQuery` and `ensureQueryData` are required, but both are now deprecated | `queryClient.query()` with the same `queryOptions()` factories |
| Rate limiting is in Phase 7, but sign-in ships in Phase 2 | Sign-in limits move to Phase 2 |
| Idempotency records need a "processing status" | Not stored: the record commits together with its result ([ADR 0006](adr/0006-outbox-and-idempotency.md)) |
| Saved views are required, but no entity is listed | `saved_view` table added |
| `tickets.update` guards attachments, but requesters lack it | Anyone who may reply may attach ([ADR 0008](adr/0008-attachment-storage.md)) |
| Agents see the tickets of their departments, but nothing links a user to a department | Team membership does ([ADR 0007](adr/0007-department-membership.md)) |
| History entries need an actor, but rules and escalations have none | The actor is empty and shown as NEXUS ([ADR 0009](adr/0009-sla-tracking-and-automation.md)) |
| Reminders, warnings and breaches are listed as notifications in the SLA section | Phase 6 writes the events, Phase 8 delivers them |
| The permission list has no "change the permissions of a role" | `settings.manage`, which only SuperAdmin has at first ([ADR 0011](adr/0011-administration.md)) |
| The spec's sidebar calls them "Customers / Requesters" | One page, Requesters: everybody who asked the viewer's departments for something |
| "Creating notifications" is listed as an idempotent request | Notifications come only from events, so a unique index on event and user does the job |

## Known limits of authentication

| Limit | Why | When it changes |
| --- | --- | --- |
| Email addresses are not verified, and a forgotten password cannot be reset, not even by an administrator | Both need email delivery, which the first version leaves out ([ADR 0011](adr/0011-administration.md)) | When email is added |
| Anyone who can reach the site can register as a Requester | The spec asks for registration | Put the site behind the company network, or add an allowed-domain setting |
| Someone can keep an account locked by repeatedly failing to sign in | Accepted price of a lockout that also stops distributed guessing | If it is abused |
| Rate limits are counted per API instance | A shared counter would make sign-in depend on Redis | If more than a few instances run |
| Administrators cannot create accounts, change names or email addresses, or end the sessions of somebody without deactivating them | People register themselves, and nobody asked for the rest. Deactivating and activating again ends all sessions, but also gives the open tickets of that person back | When it is asked for |
| Text that was not sent is lost when the session ends meanwhile | Keeping it would leave a copy in the browser of a shared computer | When it happens to someone |
| A request that read somebody's access just before it changed can keep the old one in the cache for up to a minute | Redis is optional, so a change cannot wait for it | Not planned |

## Known limits of tickets

| Limit | Why | When it changes |
| --- | --- | --- |
| Search covers number, subject and description, not comments. It matches word beginnings and knows no word forms | Finding a ticket through an internal note would reveal the note. Word forms depend on the language of each ticket | When someone needs it |
| An attachment or comment cannot be edited or removed | Not in the requirements. Deleting the ticket hides both | When it is asked for |
| Two simultaneous uploads can exceed 50 files by one or two | The limit guards against abuse, so it is not worth a lock | Not planned |
| Files are not scanned for viruses | Needs a scanning service. Until then, the type is checked by content, programs and web pages are refused, and a file is only ever downloaded, never opened as a page | Before people outside the organisation may send files |

## Known limits of lists, bulk changes and exports

| Limit | Why | When it changes |
| --- | --- | --- |
| At most 500 tickets per bulk change. More matches are refused as a whole | Each ticket is checked and saved by itself. 500 took about 2 seconds, and a request has to end before proxies give up | A background job, if larger changes are needed |
| No bulk deletion, and no bulk change of tags, category or due date | Not asked for. Deleting many tickets at once deserves its own confirmation | When it is asked for |
| The browser holds a complete export in memory until it is saved | Only then can it tell a complete file from a broken one. 300,000 tickets are 37 MB | If exports become much larger |
| An export always has the same columns | It holds what the list can show, whichever columns are visible | When someone needs it |
| The arrangement of columns stays in one browser | A phone and a wide screen need different columns | Not planned |
| Saved views cannot be shared | The spec asks for views per user. The address of a list can be sent instead | When it is asked for |
| The search in the top bar finds tickets only | People, teams and departments have searches or short lists of their own | When someone needs it |

## Known limits of SLA and workflow rules

| Limit | Why | When it changes |
| --- | --- | --- |
| An open page does not notice by itself that somebody or a rule has changed its ticket. Saving then gives the usual explained conflict | That needs a push channel ([ADR 0010](adr/0010-notifications.md)) | When people often work on the same ticket |
| A rule or breach is noticed up to 5 seconds late | The jobs poll. `Automation:IntervalSeconds` sets the pause | Not planned |
| All business hours are in the time zone of the organisation | One organisation, one zone | When a department works in another |
| Holidays are entered one by one for each set of hours | Calendars differ by country and company | An import, when someone needs it |
| Rules look at priority, department and category only, and run when a ticket is opened or one of these changes | The spec excludes a visual editor. More conditions fit into the same tables | When someone needs them |
| Changing a policy recalculates all open tickets in one transaction, and ticket changes wait meanwhile | A ticket must not be measured by half of a policy. With 60,000 open tickets the wait is [up to 3 seconds](performance.md#changing-a-policy) | When a wait reaches the limit of 20 seconds |

## Known limits of background work, audit log and caching

| Limit | Why | When it changes |
| --- | --- | --- |
| The audit log has no entries for administrative actions before Phase 7, nor for the example tickets of `--seed` | Nothing recorded the former. The latter never happened. Events of other tickets have waited in the outbox since Phase 3 and are delivered after the update | Not planned |
| Whoever owns the database could switch off the protection of the audit log | A database cannot protect itself from its owner | When a copy outside is required |
| A message that ended the whole process each time would be tried without limit | The attempt is counted after a failure, and a dead process counts nothing. Nothing can cause it today | When a consumer runs foreign code |
| If Redis fails at the moment of a change, or a request reads just before it, a renamed team can show its old name for up to ten minutes | Redis is optional, so a change cannot wait for it | Not planned |
| Rate limits are counted per instance | A shared counter would make every request depend on Redis | If more than a few instances run |
| Recent activity on the dashboard slows down as the history grows: a quarter of a second with 845,000 entries | An index for it made the same query far slower for people who see few tickets ([measurements](performance.md#what-was-tried-and-left-out)) | When it approaches half a second |

## Known limits of notifications and administration

| Limit | Why | When it changes |
| --- | --- | --- |
| Notifications appear in NEXUS only | There is no email service. The channel is separate, so that one can be added | When email is added |
| A notification can take a little over a minute to show | The browser asks once a minute ([ADR 0010](adr/0010-notifications.md)) | With a push channel |
| Changing a policy or the time zone notifies for every deadline it finds missed | Each is a real miss, and staying silent would hide it | When it disturbs someone |
| While instances of Phase 7 and 8 run together, events that the old one delivers notify nobody | The old one does not know about notifications | After the update |
| A ticket can be reopened in a department that is no longer active. An administrator has to move it | Refusing to reopen it would send the requester away | Not planned |
| Departments, teams and categories cannot be merged, and a team or category cannot move to another department | Their tickets, rules and reports hang on them | When it is asked for |
| The five roles are fixed, and each person has one | What a role sees is part of every query | When someone needs others |

## Known limits of the knowledge base

| Limit | Why | When it changes |
| --- | --- | --- |
| Changes to a published article are public at once, and earlier versions are not kept | Version history was left out on purpose. The audit log says who changed what and when, without the text | When it is asked for |
| An article's department keeps it when it is deactivated. Nobody is told to look after it | The answer may still be right ([ADR 0012](adr/0012-knowledge-base.md)). The warning before the deactivation says how many there are | When articles are often left behind |
| Search and suggestions match word beginnings and know no word forms. "Printing" does not find "printer" | As in tickets: word forms depend on the language | When someone needs it |
| Words that say nothing are left out of a subject in English only | In another language a suggestion is less exact, and nothing breaks | When the interface has other languages |
| Suggestions look at the titles of articles only | In long texts almost every word occurs somewhere | When good articles are not found |
| Text made only to be slow can hold up the browser of whoever opens it for a few seconds: 20,000 characters of nothing but list marks take about 3 | Only staff with permission to write articles could do it, and the text then appears without formatting. No simple rule finds every such text | When outsiders may write articles |

## Known limits of the dashboard and reports

| Limit | Why | When it changes |
| --- | --- | --- |
| The time to resolve is a mean, which one very old ticket can distort | EF Core cannot translate a median. The table shows how many tickets each average rests on | When the mean misleads someone |
| It is calendar time, not working time | SLA compliance measures working time. The mean answers how long requesters waited | When someone needs both |
| Figures can be up to two minutes old | One minute in the server's cache and one in the browser | Not planned |
| Reports cannot be exported | Not asked for. The ticket list behind each number can be | When it is asked for |
| Single hours are not links | The ticket list filters by day | When someone needs it |
| Moving a ticket moves its past figures to the new department | Reports describe tickets as they are now, too | When history is needed |

## Versions held back on purpose

| Package | Held at | Reason |
| --- | --- | --- |
| .NET packages | 10.x | 11.x packages target .NET 11. `global.json` also pins the SDK |
| TypeScript | 6.0 | `typescript-eslint` does not support 7 yet |
| StackExchange.Redis | 2.x | Microsoft's cache provider is built against 2.x |

`Microsoft.Bcl.Cryptography` is pinned to 10.0.16 although nothing references it directly: the JWT library asks for 10.0.2, which has a known vulnerability (CVE-2026-128145).

`eslint-plugin-jsx-a11y` has not declared support for ESLint 10. ESLint 9 is no longer maintained, so an npm override permits the combination.

## Risks

| Risk | Likelihood | Impact | Response |
| --- | --- | --- | --- |
| Supabase exposes tables through its public Data API | High if ignored | Severe | Private schema, with a test that fails if any table appears in `public` |
| SLA arithmetic is wrong around daylight saving or holidays | High | High | Pure functions with an explicit clock and time zone; edge cases written as tests first |
| One endpoint forgets the visibility filter and leaks tickets | Medium | Severe | One shared filter, a fallback deny policy, and a test per endpoint for each role |
| Refresh rotation signs users out when tabs refresh together or a reload loses the response | Medium | Medium | Web Locks between tabs and a 10-second grace period, both tested in a real browser |
| The scope is too large to finish to standard | High | High | Each phase is usable by itself and ends verified |
| OneDrive syncs `node_modules` and build output, locking files | Medium | Low | Database files are already outside it. Moving the repository out of OneDrive is recommended |
| Search slows down as tickets grow | Low | Medium | Full-text index from the first ticket migration. Under 30 ms with 100,000 tickets |
