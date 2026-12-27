# What the dashboard counts

Every number on the Overview page has one definition, written here. All of them are aggregated in PostgreSQL from the same filter as the ticket list, so a number and the list it opens cannot disagree about which tickets count.

## Whose tickets

| Report | Covers |
| --- | --- |
| Key figures, trends, breakdowns, recent activity | Every ticket the viewer may see: those of their departments, and those they asked for |
| Team workload, agent performance | Only departments where the viewer works. A manager in IT who asks Finance for something does not see how busy Finance is |

Agent performance also requires `reports.read`, which Managers and Administrators have. Deleted tickets count nowhere. Activity leaves out internal notes for people who may not read them.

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
| Comparison | The same number of days immediately before. While the period is still running, only up to the same time of day, so a morning is not compared with a whole day |
| Agent performance: resolved, average time | The resolutions above, credited to whoever owned the ticket at that moment. Later reassignment changes nothing. A ticket resolved without an owner is credited to nobody. The ten agents who resolved most are listed |

Past figures can therefore change: when a ticket is reopened, deleted or moved, it changes the figures of the days it belonged to.

## Right now

These do not depend on the chosen period.

| Number | Definition |
| --- | --- |
| Open | Neither resolved nor closed. This is wider than the status Open |
| Unassigned | Open, and without an owner |
| Overdue | Open, and past the due date. Tickets without a due date are never overdue |
| Urgent | Open, with critical or high priority |
| Upcoming deadlines | Open, and due within the next seven days |

## How fresh

Numbers are kept for up to 60 seconds, and the browser keeps them as long again. Somebody who resolves a ticket and returns at once can still see the old count, while the list behind it is already right. Ticket lists and recent activity on the page are never kept on the server. Every report says when it was calculated in `calculatedAt`.

SLA compliance and breaches arrive with the SLA engine in Phase 6.
