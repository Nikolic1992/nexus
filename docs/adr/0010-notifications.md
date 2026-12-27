# 0010. Notifications from the outbox, fetched by polling

**Status:** accepted and implemented, December 2026.

## Context

People should hear when a ticket is given to them, answered, resolved or late. The events are in the outbox already ([ADR 0006](0006-outbox-and-idempotency.md)). What is left to decide is who hears about one, how it reaches the browser, and how it can never tell somebody more than the ticket itself would.

## Decisions

**A notification is a pointer, not a text.** It holds the person, the event, the ticket, the kind and when it was read. Subject, names and the changed priority are read from the ticket when the notification is shown. There is no copy that could outlive somebody's access.

**Visibility is decided twice.** `TicketNotifier` leaves out everybody who may not see the event when it is delivered. Every read, the unread count included, applies the ticket's visibility filter again. Somebody who has left the department, lost the role or been deactivated no longer sees or counts the old ones. If they come back, so do the notifications.

**Who hears about what:**

| Event | Goes to |
| --- | --- |
| Ticket assigned | The new assignee, if they still have it |
| Priority changed, public reply, resolved | Requester, assignee and watchers |
| Internal note | Assignee, watchers and people mentioned in it, but only those who work in the department |
| Deadline approaching or missed | Assignee and watchers who work in the department. Without an assignee, the team; without a team as well, the managers of the department |

- Nobody hears about what they did themselves. For what NEXUS did by itself there is nobody to leave out.
- A mention is a list of people that the writer picked, not a name found in the text. Only people who can read internal notes on that ticket can be picked. A mention of anybody else is refused, so that nobody believes a colleague was told.
- Somebody who is mentioned gets one notification, of the kind "mentioned", not a second one for the note.

**Once for each event and person.** The rows are written in the transaction that marks the event as delivered. When another consumer fails, the event comes again and finds the rows. A unique index on event and person has the last word.

**The browser asks once a minute.** One small request for the number of unread notifications, only while the tab is visible, and at once when somebody returns to it. The list is loaded when it is opened.

**Channels are separate from the decision who to tell.** `INotificationChannel` receives an event and its recipients. The notification centre is the only one today. Preferences are stored for each kind *and* channel. An email channel would only note in the database what it has to send, because it runs inside the delivery's transaction, and send it afterwards.

**An update does not notify about the past.** The migration marks every event that is still waiting. Those go to the audit log and notify nobody. Independently of that, an event older than one day never notifies: failed work that is retried a week later must not announce an approaching deadline. Events that were delivered before the update are not delivered again.

**Read or not, a notification is deleted after 90 days** by the usual clean-up. The history of the ticket stays.

## Why polling and not a push channel

| | Polling | SignalR or server-sent events |
| --- | --- | --- |
| Delay | Up to a minute, plus 5 seconds for the outbox | About 5 seconds, because the outbox is polled as well |
| Load | 500 open tabs make 8 requests a second. The count takes 5 ms with 5,000 unread notifications that the person cannot see | One open connection for each tab, on every instance |
| Several instances | Nothing to do | A backplane, which would make Redis necessary. It is optional today |
| Access tokens | Checked with each request, as everywhere | A connection outlives its token of 10 minutes. Ending it when somebody is deactivated is extra work, and easy to forget |
| Proxies | Nothing to do | Time limits and buffering have to be configured |

Being told within a minute is enough for work that is measured in hours. Push would be worth its price for chat or for seeing who else is looking at a ticket.

## Consequences

- Open pages do not update by themselves. The bell shows that something happened; the page loads the present when it is opened or returned to.
- The count stops at 99 and is shown as "99+".
- A change to a policy or the time zone that finds many deadlines missed notifies for each of them.
- During an update with several instances, an old instance can still deliver an event, and nobody is notified about it.
- Counting looks at the ticket behind each unread notification. An index of unread notifications keeps that cheap.

## Alternatives

| Alternative | Why not |
| --- | --- |
| Storing the finished text | A subject or a name would stay readable after the access is gone, and an old name after it changed |
| Notifying from the command that changes the ticket | Rules and deadlines would need their own way, and a slow channel would slow down saving |
| Finding mentions by reading `@name` | Two people can share a name, and the wrong one would be told about an internal note |
