using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// Checks that the department, team, assignee, category and tags in a request exist and fit together, and
/// reports a mismatch next to the field that caused it.
/// </summary>
public sealed class TicketReferences(
    IApplicationDbContext db, ITicketSql sql, IAdministrationSql locks, TimeProvider timeProvider)
{
    /// <summary>
    /// The people who can be given work: active, allowed to update tickets, and a member of the team, or of
    /// any team in the department when no team is chosen.
    /// </summary>
    public IQueryable<ApplicationUser> AssignableUsers(Guid organizationId, IReadOnlyCollection<Guid> departmentIds, Guid? teamId)
    {
        var teams = teamId is null
            ? db.Teams.Where(t => t.IsActive && departmentIds.Contains(t.DepartmentId))
            : db.Teams.Where(t => t.IsActive && t.Id == teamId);

        return db.Users.Where(u =>
            u.IsActive
            && u.OrganizationId == organizationId
            && db.TeamMembers.Any(m => m.UserId == u.Id && teams.Any(t => t.Id == m.TeamId))
            && db.UserRoles.Any(ur => ur.UserId == u.Id
                && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.TicketsUpdate)));
    }

    /// <summary>
    /// Everything that is chosen stays usable until the transaction ends, so a ticket cannot arrive at a team
    /// or person that an administrator is deactivating at this moment.
    /// </summary>
    public async Task<(TicketPlacement Placement, PlacementNames Names)> ResolvePlacementAsync(
        Guid organizationId, Guid departmentId, Guid? teamId, Guid? assigneeId, CancellationToken cancellationToken)
    {
        await locks.HoldPlacementAsync(departmentId, teamId, assigneeId, cancellationToken);

        var department = await db.Departments
            .Where(d => d.Id == departmentId && d.OrganizationId == organizationId && d.IsActive)
            .Select(d => d.Name)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new RequestValidationException("departmentId", "Choose a department from the list.");

        string? team = null;
        string? assignee = null;

        if (teamId is not null)
        {
            team = await db.Teams
                .Where(t => t.Id == teamId && t.DepartmentId == departmentId && t.IsActive)
                .Select(t => t.Name)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new RequestValidationException("teamId", "Choose a team of this department.");
        }

        if (assigneeId is not null)
        {
            assignee = await AssignableUsers(organizationId, [departmentId], teamId)
                .Where(u => u.Id == assigneeId)
                .Select(u => u.DisplayName)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new RequestValidationException(
                    "assigneeId",
                    teamId is null ? "Choose an agent who works in this department." : "Choose an agent who belongs to this team.");
        }

        return (new TicketPlacement(departmentId, teamId, assigneeId), new PlacementNames(department, team, assignee, null));
    }

    /// <summary>For a placement that was resolved in an earlier transaction, such as for a bulk change.</summary>
    public async Task EnsureStillUsableAsync(Guid organizationId, TicketPlacement placement, CancellationToken cancellationToken)
    {
        var (departmentId, teamId, assigneeId) = placement;
        await locks.HoldPlacementAsync(departmentId, teamId, assigneeId, cancellationToken);
        var people = AssignableUsers(organizationId, [departmentId], teamId);

        if (!await db.Departments.AnyAsync(
            d => d.Id == departmentId
                && d.IsActive
                && (teamId == null || db.Teams.Any(t => t.Id == teamId && t.IsActive))
                && (assigneeId == null || people.Any(u => u.Id == assigneeId)),
            cancellationToken))
        {
            throw new DomainException(
                "ticket.placement_gone", "This department, team or person can no longer be given tickets.");
        }
    }

    /// <summary>
    /// A ticket that is opened again may belong to somebody who has left since. It then goes back to the team
    /// instead of waiting for a person who will not come.
    /// </summary>
    public async Task ReleaseFromGoneAssigneeAsync(
        Ticket ticket, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (ticket.AssigneeId is not { } assigneeId)
        {
            return;
        }

        await locks.HoldPlacementAsync(ticket.DepartmentId, ticket.TeamId, assigneeId, cancellationToken);

        if (!await AssignableUsers(ticket.OrganizationId, [ticket.DepartmentId], ticket.TeamId)
            .AnyAsync(u => u.Id == assigneeId, cancellationToken))
        {
            await UnassignAsync(ticket, actorId, now, cancellationToken);
        }
    }

    /// <summary>The team keeps the ticket.</summary>
    public async Task UnassignAsync(Ticket ticket, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var names = await CurrentNamesAsync(ticket, cancellationToken);
        ticket.Place(
            new TicketPlacement(ticket.DepartmentId, ticket.TeamId, null), names, names with { Assignee = null }, actorId, now);
    }

    /// <summary>
    /// Why tickets of a department can no longer be given to this team or person, or null when they can. For
    /// rules and escalations, which were checked when somebody wrote them and may have aged since.
    /// </summary>
    public async Task<string?> TeamProblemAsync(
        Guid departmentId, Guid teamId, Guid? assigneeId, CancellationToken cancellationToken)
    {
        var team = await (
            from candidate in db.Teams
            join department in db.Departments on candidate.DepartmentId equals department.Id
            where candidate.Id == teamId
            select new
            {
                candidate.Name,
                candidate.IsActive,
                candidate.DepartmentId,
                department.OrganizationId,
                Department = department.Name,
                IsDepartmentActive = department.IsActive,
            }).SingleAsync(cancellationToken);

        if (!team.IsActive || !team.IsDepartmentActive)
        {
            return $"The team \"{team.Name}\" is no longer active.";
        }

        if (team.DepartmentId != departmentId)
        {
            return $"The team \"{team.Name}\" belongs to {team.Department}, and the ticket does not.";
        }

        if (assigneeId is null || await AssignableUsers(team.OrganizationId, [departmentId], teamId)
            .AnyAsync(u => u.Id == assigneeId, cancellationToken))
        {
            return null;
        }

        var person = await db.Users.Where(u => u.Id == assigneeId).Select(u => u.DisplayName).SingleAsync(cancellationToken);
        return $"{person} can no longer be given tickets of the team \"{team.Name}\".";
    }

    /// <summary>The names behind a ticket's current placement, whether or not they could still be chosen.</summary>
    public Task<PlacementNames> CurrentNamesAsync(Ticket ticket, CancellationToken cancellationToken) =>
        db.Departments
            .Where(d => d.Id == ticket.DepartmentId)
            .Select(d => new PlacementNames(
                d.Name,
                db.Teams.Where(t => t.Id == ticket.TeamId).Select(t => t.Name).SingleOrDefault(),
                db.Users.Where(u => u.Id == ticket.AssigneeId).Select(u => u.DisplayName).SingleOrDefault(),
                db.TicketCategories.Where(c => c.Id == ticket.CategoryId).Select(c => c.Name).SingleOrDefault()))
            .SingleAsync(cancellationToken);

    public Task<string?> CategoryNameAsync(Guid? categoryId, CancellationToken cancellationToken) =>
        db.TicketCategories.Where(c => c.Id == categoryId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);

    public async Task<string?> ResolveCategoryAsync(Guid departmentId, Guid? categoryId, CancellationToken cancellationToken) =>
        categoryId is null
            ? null
            : await db.TicketCategories
                .Where(c => c.Id == categoryId && c.DepartmentId == departmentId && c.IsActive)
                .Select(c => c.Name)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new RequestValidationException("categoryId", "Choose a category of this department.");

    public async Task<IReadOnlyList<Tag>> ResolveTagsAsync(
        Guid organizationId, IReadOnlyList<string>? names, CancellationToken cancellationToken) =>
        names is null or { Count: 0 }
            ? []
            : await sql.GetOrCreateTagsAsync(
                organizationId, names.Select(Tag.Normalize).ToHashSet(StringComparer.Ordinal), cancellationToken);

    /// <summary>Stored in UTC. A new due date has to lie ahead; an existing one may of course have passed.</summary>
    public DateTimeOffset? ResolveDueDate(DateTimeOffset? dueAt)
    {
        if (dueAt <= timeProvider.GetUtcNow())
        {
            throw new RequestValidationException("dueAt", "Choose a time in the future.");
        }

        return dueAt?.ToUniversalTime();
    }
}
