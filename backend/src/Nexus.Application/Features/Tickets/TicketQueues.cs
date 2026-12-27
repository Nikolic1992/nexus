using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>The unfinished tickets of one team, or those of a department that no team has yet.</summary>
/// <param name="WaitingSince">When the oldest ticket without an assignee was opened.</param>
public sealed record TicketQueue(
    NamedReference Department,
    NamedReference? Team,
    int Open,
    int Unassigned,
    int Overdue,
    int Urgent,
    DateTimeOffset? WaitingSince);

/// <summary>Counts for the queues and for the dashboard's workload, so that the two cannot disagree.</summary>
internal static class TicketQueues
{
    public static async Task<List<TicketQueue>> ReadAsync(
        this IApplicationDbContext db, TicketViewer viewer, DateTimeOffset now, CancellationToken cancellationToken)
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
                WaitingSince = g.Where(t => t.AssigneeId == null).Min(t => (DateTimeOffset?)t.CreatedAt),
            })
            .ToListAsync(cancellationToken);

        // Teams without work are listed too, because they are the ones that could take some.
        var teams = await (
            from team in db.Teams
            join department in db.Departments on team.DepartmentId equals department.Id
            where department.OrganizationId == viewer.OrganizationId
                && (viewer.SeesWholeOrganization || viewer.DepartmentIds.Contains(department.Id))
            select new { Team = new NamedReference(team.Id, team.Name), team.IsActive, DepartmentId = department.Id })
            .ToListAsync(cancellationToken);
        var departments = await db.Departments
            .Where(d => d.OrganizationId == viewer.OrganizationId)
            .Select(d => new NamedReference(d.Id, d.Name))
            .ToDictionaryAsync(d => d.Id, cancellationToken);

        var withTeam = teams
            .Select(t => (t.Team, t.IsActive, t.DepartmentId, Count: counts.Find(c => c.TeamId == t.Team.Id)))
            .Where(t => t.IsActive || t.Count is not null)
            .Select(t => new TicketQueue(
                departments[t.DepartmentId], t.Team,
                t.Count?.Open ?? 0, t.Count?.Unassigned ?? 0, t.Count?.Overdue ?? 0, t.Count?.Urgent ?? 0,
                t.Count?.WaitingSince));
        var withoutTeam = counts
            .Where(c => c.TeamId is null)
            .Select(c => new TicketQueue(
                departments[c.DepartmentId], Team: null, c.Open, c.Unassigned, c.Overdue, c.Urgent, c.WaitingSince));

        return [.. withTeam.Concat(withoutTeam)];
    }
}

/// <summary>
/// The queues of the departments the caller works in. Not cached: whoever takes a ticket expects the
/// number to change.
/// </summary>
public sealed class ListQueuesHandler(IApplicationDbContext db, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<TicketQueue>> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var queues = await db.ReadAsync(viewer, timeProvider.GetUtcNow(), cancellationToken);

        // What no team has yet comes first in its department: somebody has to pass it on.
        return [.. queues
            .OrderBy(q => q.Department.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(q => q.Team is not null)
            .ThenBy(q => q.Team?.Name, StringComparer.OrdinalIgnoreCase)];
    }
}
