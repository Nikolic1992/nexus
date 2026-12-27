using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Messaging;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Notifications;

/// <summary>One way to reach people.</summary>
/// <remarks>
/// Runs in the transaction that marks the event as delivered. A channel that leaves the database, such as
/// email, should only note there what it has to send, and send it afterwards.
/// </remarks>
public interface INotificationChannel
{
    NotificationChannel Channel { get; }

    Task DeliverAsync(
        TicketHistoryEntry cause, IReadOnlyCollection<(Guid UserId, NotificationKind Kind)> recipients, CancellationToken cancellationToken);
}

/// <summary>The notification centre.</summary>
public sealed class InAppChannel(IApplicationDbContext db, TimeProvider timeProvider) : INotificationChannel
{
    public NotificationChannel Channel => NotificationChannel.InApp;

    public async Task DeliverAsync(
        TicketHistoryEntry cause, IReadOnlyCollection<(Guid UserId, NotificationKind Kind)> recipients, CancellationToken cancellationToken)
    {
        // A message comes again when another consumer failed after this one. The unique index has the last word.
        var told = await db.Notifications.Where(n => n.EventId == cause.Id).Select(n => n.UserId).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        db.Notifications.AddRange(recipients
            .Where(r => !told.Contains(r.UserId))
            .Select(r => Notification.Create(r.UserId, cause, r.Kind, now)));
    }
}

/// <summary>
/// Decides who hears about an event on a ticket: whom it concerns, without the person who caused it, without
/// those who may not see it, and without those who do not want to (ADR 0010).
/// </summary>
public sealed class TicketNotifier(
    IApplicationDbContext db, IEnumerable<INotificationChannel> channels, TimeProvider timeProvider) : IOutboxConsumer
{
    /// <summary>
    /// Older events are history. They come up when failed work is retried days later, and nobody should then
    /// hear that a deadline is approaching.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private static readonly HashSet<string> Interesting =
    [
        .. new[]
        {
            TicketAction.Created, TicketAction.AssignmentChanged, TicketAction.PriorityChanged, TicketAction.StatusChanged,
            TicketAction.CommentAdded, TicketAction.SlaApproaching, TicketAction.SlaBreached,
        }.Select(TicketEvent.TypeOf),
    ];

    public bool WantsToHear(string type) => Interesting.Contains(type);

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var about = TicketEvent.Read(message);

        if (about.IsPast || message.OccurredAt < timeProvider.GetUtcNow() - MaxAge)
        {
            return;
        }

        var cause = await db.TicketHistory.AsNoTracking().SingleAsync(h => h.Id == about.HistoryId, cancellationToken);
        var ticket = await db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == cause.TicketId && t.DeletedAt == null)
            .Select(t => new TicketParties(t.Id, t.OrganizationId, t.DepartmentId, t.TeamId, t.RequesterId, t.AssigneeId))
            .SingleOrDefaultAsync(cancellationToken);

        if (ticket is null)
        {
            return;
        }

        var concerned = await FindAsync(cause, ticket, cancellationToken);
        concerned.Remove(cause.ActorId ?? Guid.Empty);
        var ids = concerned.Keys.ToArray();

        if (ids.Length == 0)
        {
            return;
        }

        // Asked of the database now: people change teams between an event and its delivery.
        var staff = db.StaffOf(ticket.OrganizationId, ticket.DepartmentId).Where(u => ids.Contains(u.Id)).Select(u => u.Id);
        var allowed = await (cause.IsInternal
            ? staff
            : staff.Union(db.ReadersIn(ticket.OrganizationId)
                .Where(u => u.Id == ticket.RequesterId && ids.Contains(u.Id)).Select(u => u.Id)))
            .ToListAsync(cancellationToken);
        var declined = await db.NotificationPreferences
            .Where(p => allowed.Contains(p.UserId) && !p.IsEnabled)
            .Select(p => new { p.UserId, p.Kind, p.Channel })
            .ToListAsync(cancellationToken);

        foreach (var channel in channels)
        {
            await channel.DeliverAsync(
                cause,
                [.. allowed
                    .Select(id => (UserId: id, Kind: concerned[id]))
                    .Where(r => !declined.Exists(d => d.UserId == r.UserId && d.Kind == r.Kind && d.Channel == channel.Channel))],
                cancellationToken);
        }
    }

    private async Task<Dictionary<Guid, NotificationKind>> FindAsync(
        TicketHistoryEntry cause, TicketParties ticket, CancellationToken cancellationToken)
    {
        switch (cause.Action)
        {
            case TicketAction.Created:
            case TicketAction.AssignmentChanged:
                return Tell(NotificationKind.Assigned, await NewAssigneeAsync(cause, cancellationToken));
            case TicketAction.PriorityChanged:
                return Tell(NotificationKind.PriorityChanged, await PartiesAsync(ticket, cancellationToken));
            case TicketAction.StatusChanged when cause.Changes.Any(c => c.Field == "status" && c.To == nameof(TicketStatus.Resolved)):
                return Tell(NotificationKind.Resolved, await PartiesAsync(ticket, cancellationToken));
            case TicketAction.CommentAdded:
                var told = Tell(NotificationKind.Commented, await PartiesAsync(ticket, cancellationToken));

                // Being named says more than that there is a note.
                foreach (var id in await db.TicketMentions
                    .Where(m => m.EventId == cause.Id).Select(m => m.UserId).ToListAsync(cancellationToken))
                {
                    told[id] = NotificationKind.Mentioned;
                }

                return told;
            case TicketAction.SlaApproaching:
                return Tell(NotificationKind.SlaApproaching, await ResponsibleAsync(ticket, cancellationToken));
            case TicketAction.SlaBreached:
                return Tell(NotificationKind.SlaBreached, await ResponsibleAsync(ticket, cancellationToken));
            default:
                return [];
        }
    }

    private static Dictionary<Guid, NotificationKind> Tell(NotificationKind kind, IEnumerable<Guid> people) =>
        people.Distinct().ToDictionary(id => id, _ => kind);

    /// <summary>
    /// Whoever got the ticket with this change, as long as they still have it. The history itself holds only
    /// the name.
    /// </summary>
    private Task<List<Guid>> NewAssigneeAsync(TicketHistoryEntry cause, CancellationToken cancellationToken) =>
        db.TicketAssignments
            .Where(a => a.TicketId == cause.TicketId && a.StartedAt == cause.OccurredAt && a.EndedAt == null)
            .Select(a => a.AssigneeId)
            .ToListAsync(cancellationToken);

    /// <summary>Who asked, who works on it, and who watches it.</summary>
    private async Task<List<Guid>> PartiesAsync(TicketParties ticket, CancellationToken cancellationToken)
    {
        var people = await WatchersAsync(ticket, cancellationToken);
        people.Add(ticket.RequesterId);

        if (ticket.AssigneeId is { } assigneeId)
        {
            people.Add(assigneeId);
        }

        return people;
    }

    /// <summary>
    /// For deadlines: the assignee and the watchers. While nobody has the ticket, its team, or the managers of
    /// the department when it has no team either. Otherwise the tickets that most need somebody would alarm
    /// nobody.
    /// </summary>
    private async Task<List<Guid>> ResponsibleAsync(TicketParties ticket, CancellationToken cancellationToken)
    {
        var people = await WatchersAsync(ticket, cancellationToken);

        if (ticket.AssigneeId is { } assigneeId)
        {
            people.Add(assigneeId);
        }
        else if (ticket.TeamId is { } teamId)
        {
            people.AddRange(await db.TeamMembers.Where(m => m.TeamId == teamId).Select(m => m.UserId).ToListAsync(cancellationToken));
        }
        else
        {
            people.AddRange(await db.StaffOf(ticket.OrganizationId, ticket.DepartmentId)
                .Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id
                    && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Manager)))
                .Select(u => u.Id)
                .ToListAsync(cancellationToken));
        }

        return people;
    }

    private Task<List<Guid>> WatchersAsync(TicketParties ticket, CancellationToken cancellationToken) =>
        db.TicketWatchers.Where(w => w.TicketId == ticket.Id).Select(w => w.UserId).ToListAsync(cancellationToken);

    private sealed record TicketParties(
        Guid Id, Guid OrganizationId, Guid DepartmentId, Guid? TeamId, Guid RequesterId, Guid? AssigneeId);
}
