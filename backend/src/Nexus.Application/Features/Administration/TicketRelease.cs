using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Administration;

/// <summary>
/// Takes open tickets from people who can no longer work on them. They go back to their team, where somebody
/// else finds them in the queue. The numbers in a warning come from the same conditions.
/// </summary>
public sealed class TicketRelease(
    IApplicationDbContext db, IAdministrationSql sql, TicketReferences references, TimeProvider timeProvider)
{
    /// <summary>For somebody who is deactivated or may no longer work on tickets.</summary>
    public IQueryable<Ticket> AllOf(Guid userId) =>
        db.Tickets.Unfinished().Where(t => t.DeletedAt == null && t.AssigneeId == userId);

    /// <summary>
    /// Tickets of a team, and those of the department without a team unless the person is in another active
    /// team there.
    /// </summary>
    /// <param name="team">The team that is left or deactivated.</param>
    /// <param name="userId">Who leaves it, or nobody in particular for all of its members.</param>
    public IQueryable<Ticket> LostWithTeam(Team team, Guid? userId)
    {
        var (teamId, departmentId) = (team.Id, team.DepartmentId);

        return db.Tickets.Unfinished().Where(t =>
            t.DeletedAt == null
            && t.AssigneeId != null
            && (userId == null || t.AssigneeId == userId)
            && (t.TeamId == teamId
                || (t.TeamId == null
                    && t.DepartmentId == departmentId
                    && db.TeamMembers.Any(m => m.TeamId == teamId && m.UserId == t.AssigneeId)
                    && !db.TeamMembers.Any(m => m.UserId == t.AssigneeId && m.TeamId != teamId
                        && db.Teams.Any(other => other.Id == m.TeamId && other.IsActive && other.DepartmentId == departmentId)))));
    }

    /// <summary>Returns how many there were. Has to come before the membership is removed.</summary>
    public async Task<int> ReleaseAsync(IQueryable<Ticket> tickets, Guid actorId, CancellationToken cancellationToken)
    {
        var ids = await tickets.Select(t => t.Id).ToListAsync(cancellationToken);

        if (ids.Count == 0)
        {
            return 0;
        }

        // Selected again under the lock: somebody may just have resolved one or passed it on.
        await sql.LockTicketsAsync(ids, cancellationToken);
        var held = await tickets
            .Where(t => ids.Contains(t.Id))
            .Include(t => t.Assignments.Where(a => a.EndedAt == null))
            .OrderBy(t => t.Id)
            .ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        foreach (var ticket in held)
        {
            await references.UnassignAsync(ticket, actorId, now, cancellationToken);
        }

        return held.Count;
    }
}
