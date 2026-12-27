# What the dashboard and the reports count

Every number on the Overview and Reports pages has one definition, written here. All of them are aggregated in PostgreSQL from the same filter as the ticket list, so a number and the list it opens cannot disagree about which tickets count.

## Whose tickets

| Report | Covers |
| --- | --- |
| Key figures, trends, breakdowns, recent activity | Every ticket the viewer may see: those of their departments, and those they asked for |
| Team workload, agent performance, everything about the SLA, all of the Reports page | Only departments where the viewer works. A manager in IT who asks Finance for something does not see how busy Finance is |

Agent performance and the Reports page also require `reports.read`, which Managers and Administrators have at first. Deleted tickets count nowhere. Activity leaves out internal notes for people who may not read them.

## Which days

Days begin at midnight in the time zone of the organisation, not of the server or the reader. "Last 30 days" is today and the 29 days before it. A custom period has 1 to 366 days and cannot end in the future.

On the day the clocks change, a day has 23 or 25 hours. The hour that repeats in autumn appears twice, and the one that is skipped in spring does not appear.

| Length of the period | One point per |
| --- | --- |
| 1 day | Hour. Hours that have not begun are left out |
| Up to 31 days | Day |
| Up to 183 days | Week, from Monday. The first and last are cut to the period |
| Longer | Month, cut the same way |

## In the period

| Number | Definition |
| --- | --- |
| Total tickets, Created | Tickets opened in the period, whatever became of them |
| Resolved | Tickets whose current resolution falls in the period, whenever they were opened. Closing keeps the resolution. Reopening removes it, so the ticket stops counting until it is resolved again, and then counts on the later day |
| Average time to resolve | Mean time from opening to that resolution, in calendar time: nights, weekends and waiting for the requester included |
| By status, priority, department | The tickets opened in the period, split by what they are **now**. Each split adds up to the total |
| SLA compliance | Targets met, as a share of targets that were met or missed. First response and resolution count separately. A target is met on the day it was completed in time, and missed on the day of its deadline, whether it has been completed since or not. Rounded down, so 100% means none was missed |
| Comparison | The same number of days immediately before. While the period is still running, only up to the same time of day, so a morning is not compared with a whole day |
| Agent performance: resolved, average time | The resolutions above, credited to whoever owned the ticket at that moment. Later reassignment changes nothing. A ticket resolved without an owner is credited to nobody. The ten agents who resolved most are listed |

Past figures can therefore change: when a ticket is reopened, deleted or moved, it changes the figures of the days it belonged to.

## Right now

These do not depend on the chosen period.

| Number | Definition |
| --- | --- |
| Open | Neither resolved nor closed. This is wider than the status Open |
| Unassigned | Open, and without an owner |
| Overdue | Open, and past the due date that somebody entered. Tickets without a due date are never overdue |
| SLA breached | Open, and past the deadline of a target that is not completed |
| Urgent | Open, with critical or high priority |
| Upcoming due dates | Open, and due within the next seven days. Requesters see it as "Upcoming deadlines" |
| Next SLA deadlines | Targets whose clock is running, by deadline |

**Overdue and SLA breached are independent.** The due date is a promise that a person made for one ticket. An SLA deadline comes from the policy of its department. A ticket can be past either, both or none, and one never changes the other.

## Reports

The numbers mean the same as above, and tests compare them with separate SQL. The Reports page adds three things.

| Report | Definition |
| --- | --- |
| Service, by department, team or category | Created, Resolved, Average time to resolve, SLA compliance for both targets, and Open. A ticket counts where it is **now**, not where it was. Tickets without a team or a category have a row of their own |
| Totals | Of all rows, not only of the page shown. The average is that of the tickets, not of the rows |
| Agents | The table of the dashboard with everybody in it, not only the first ten. An agent appears with a resolution in the period or an open ticket now |
| Backlog | Unfinished tickets at the end of each step: opened by then, and not resolved by then. It uses the resolution that stands today, so a ticket that was resolved and reopened counts as unfinished all along |
| SLA over time | Targets of both kinds, on the day they were met or missed |

Overview and Reports can differ for somebody who also asks other departments for something: Overview counts those tickets, Reports only the work of the viewer's own departments.

Deactivated departments, teams, categories and people stay in the reports of the time they worked.

## How fresh

Numbers are kept for up to 60 seconds, and the browser keeps them as long again. Somebody who resolves a ticket and returns at once can still see the old count, while the list behind it is already right. Ticket lists and recent activity on the page are never kept on the server. Every report says when it was calculated in `calculatedAt`.

## How the SLA is measured

- **Time** is working time in the business hours of the policy, in the time zone of the organisation. A period belongs to the day it begins. A holiday cancels the periods that begin on it, not the end of a night shift from the evening before. When the clocks change, the hours that really pass are counted.
- **Policy.** The one of the ticket's department, otherwise the general one. A policy can leave out a target or a priority, which is then not measured.
- **First response** runs from the opening until somebody other than the requester replies publicly, or the ticket is resolved. It never starts again.
- **Resolution** runs until the ticket is resolved. It stands still while the ticket waits for the requester, and goes on while it waits internally. Reopening continues where it stopped.
- **Changes.** A new priority, department, policy or timetable applies at once. Working time already used stays used. A missed target stays missed, with the deadline it had.
- **At risk** begins when the share set in the policy, 80% at first, has been used.
- **Countdowns** show time on the clock, not working time, because that is what tells somebody when to look again. Only a paused target shows the working time that is left.
- **Tickets that are older than the policy** are measured from the moment it first covered them.
