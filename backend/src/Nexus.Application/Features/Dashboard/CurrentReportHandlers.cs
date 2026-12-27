using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Dashboard;

/// <summary>
/// The open tickets of each team in the departments the caller works in. Empty for people who work in none.
/// </summary>
public sealed class DashboardWorkloadHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<DashboardWorkload> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();

        return await cache.GetAsync(viewer, "workload", period: null, async (db, ct) =>
        {
            var queues = await db.ReadAsync(viewer, now, ct);

            return new DashboardWorkload(
                [.. queues
                    .Select(q => new TeamWorkload(q.Department, q.Team, q.Open, q.Unassigned, q.Overdue, q.Urgent))
                    .OrderByDescending(t => t.Open)
                    .ThenBy(t => t.Department.Name, StringComparer.Ordinal)
                    .ThenBy(t => t.Team?.Name, StringComparer.Ordinal)],
                now);
        }, cancellationToken);
    }
}

/// <summary>
/// The latest events on tickets the caller can see. Not cached, because it shows tickets and not numbers
/// about them.
/// </summary>
public sealed class DashboardActivityHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    private const int MaxItems = 12;

    public async Task<IReadOnlyList<DashboardActivityItem>> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        var entries = await (
            from entry in db.TicketHistory.AsNoTracking().VisibleTo(db.Tickets, viewer)
            join ticket in db.Tickets on entry.TicketId equals ticket.Id
            from actor in db.Users.Where(u => u.Id == entry.ActorId).DefaultIfEmpty()
            orderby entry.OccurredAt descending, entry.Id descending
            select new
            {
                entry.Id,
                TicketId = ticket.Id,
                ticket.Number,
                ticket.Subject,
                Actor = actor == null ? null : new PersonReference(actor.Id, actor.DisplayName),
                entry.Action,
                entry.IsInternal,
                entry.Changes,
                entry.OccurredAt,
            })
            .Take(MaxItems)
            .ToListAsync(cancellationToken);

        var hidden = await db.FindHiddenLinksAsync(viewer, entries.SelectMany(e => e.Changes), cancellationToken);

        return [.. entries.Select(e => new DashboardActivityItem(
            e.Id,
            new ActivityTicket(e.TicketId, TicketNumber.Format(e.Number), e.Subject),
            e.Actor,
            e.Action,
            e.IsInternal,
            // The earlier description can fill pages, and the ticket's own history shows it.
            [.. e.Changes.Where(c => c.Field != "description" && !hidden.Contains(c))],
            e.OccurredAt))];
    }
}
