using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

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
            var counts = await db.Tickets
                .HandledBy(viewer)
                .Unfinished()
                .GroupBy(t => new { t.DepartmentId, t.TeamId })
                .Select(g => new
                {
                    g.Key.DepartmentId,
                    g.Key.TeamId,
                    Open = g.Count(),
                    Unassigned = g.Count(t => t.AssigneeId == null),
                    Overdue = g.Count(t => t.DueAt < now),
                    Urgent = g.Count(t => t.Priority == TicketPriority.Critical || t.Priority == TicketPriority.High),
                })
                .ToListAsync(ct);

            // Teams without work are listed too, because they are the ones that could take some.
            var teams = await (
                from team in db.Teams
                join department in db.Departments on team.DepartmentId equals department.Id
                where department.OrganizationId == viewer.OrganizationId
                    && (viewer.SeesWholeOrganization || viewer.DepartmentIds.Contains(department.Id))
                select new { Team = new NamedReference(team.Id, team.Name), team.IsActive, DepartmentId = department.Id })
                .ToListAsync(ct);
            var departments = await db.Departments
                .Where(d => d.OrganizationId == viewer.OrganizationId)
                .Select(d => new NamedReference(d.Id, d.Name))
                .ToDictionaryAsync(d => d.Id, ct);

            var withTeam = teams
                .Select(t => (t.Team, t.IsActive, t.DepartmentId, Count: counts.Find(c => c.TeamId == t.Team.Id)))
                .Where(t => t.IsActive || t.Count is not null)
                .Select(t => new TeamWorkload(
                    departments[t.DepartmentId], t.Team,
                    t.Count?.Open ?? 0, t.Count?.Unassigned ?? 0, t.Count?.Overdue ?? 0, t.Count?.Urgent ?? 0));
            var withoutTeam = counts
                .Where(c => c.TeamId is null)
                .Select(c => new TeamWorkload(
                    departments[c.DepartmentId], Team: null, c.Open, c.Unassigned, c.Overdue, c.Urgent));

            return new DashboardWorkload(
                [.. withTeam.Concat(withoutTeam)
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
            join actor in db.Users on entry.ActorId equals actor.Id
            orderby entry.OccurredAt descending, entry.Id descending
            select new
            {
                entry.Id,
                TicketId = ticket.Id,
                ticket.Number,
                ticket.Subject,
                Actor = new PersonReference(actor.Id, actor.DisplayName),
                entry.Action,
                entry.IsInternal,
                entry.Changes,
                entry.OccurredAt,
            })
            .Take(MaxItems)
            .ToListAsync(cancellationToken);

        return [.. entries.Select(e => new DashboardActivityItem(
            e.Id,
            new ActivityTicket(e.TicketId, TicketNumber.Format(e.Number), e.Subject),
            e.Actor,
            e.Action,
            e.IsInternal,
            // The earlier description can fill pages, and the ticket's own history shows it.
            [.. e.Changes.Where(c => c.Field != "description")],
            e.OccurredAt))];
    }
}
