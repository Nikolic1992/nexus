using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Common;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// Whose eyes a request looks through. The role decides which tickets are in reach, and permissions
/// decide what may be done with them (ADR 0007).
/// </summary>
/// <param name="TimeZone">Of the organisation. Days in filters and reports begin and end by it.</param>
/// <param name="DepartmentIds">Departments this person works in. Always empty for a Requester.</param>
public sealed record TicketViewer(
    Guid UserId,
    Guid OrganizationId,
    TimeZoneInfo TimeZone,
    bool SeesWholeOrganization,
    IReadOnlyList<Guid> DepartmentIds,
    IReadOnlyList<string> Permissions)
{
    /// <summary>
    /// Identifies the set of tickets that <see cref="TicketVisibility"/> lets through, inside the
    /// organisation. Whatever is cached about tickets has to carry it in the key, so everything that the
    /// filter looks at has to be part of it.
    /// </summary>
    public string Scope
    {
        get
        {
            if (SeesWholeOrganization)
            {
                return "all";
            }

            // Hashed, because the length of a cache key is limited and the number of departments is not.
            var departments = SHA256.HashData(DepartmentIds.Order().SelectMany(id => id.ToByteArray()).ToArray());
            return $"{UserId:N}:{Convert.ToHexStringLower(departments)}";
        }
    }

    /// <summary>
    /// True for people who handle the department's tickets. An IT agent who asks HR for something is an
    /// ordinary requester there: no internal notes, and no working on their own request.
    /// </summary>
    public bool WorksIn(Guid departmentId) => SeesWholeOrganization || DepartmentIds.Contains(departmentId);

    public bool May(string permission) => Permissions.Contains(permission);

    public bool May(string permission, Guid departmentId) => May(permission) && WorksIn(departmentId);

    public void Demand(string permission, Guid departmentId)
    {
        if (!May(permission))
        {
            throw new AccessDeniedException("Your role does not include this. Ask an administrator if you need it.");
        }

        if (!WorksIn(departmentId))
        {
            throw new AccessDeniedException("Only the department that handles this ticket can do that.");
        }
    }

    /// <summary>Reopening is open to the requester as well. Everything else is for the handling department.</summary>
    public bool MayMoveTo(TicketStatus target, Guid departmentId) => target switch
    {
        TicketStatus.Reopened => May(Identity.Permissions.TicketsReopen),
        TicketStatus.Closed => May(Identity.Permissions.TicketsClose, departmentId),
        _ => May(Identity.Permissions.TicketsUpdate, departmentId),
    };
}

public sealed class TicketViewerReader(IApplicationDbContext db, IUserAccessReader accessReader)
{
    public async Task<TicketViewer> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var access = await accessReader.GetAsync(userId, cancellationToken);
        var user = await db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new
            {
                u.OrganizationId,
                TimeZoneId = db.Organizations.Where(o => o.Id == u.OrganizationId).Select(o => o.TimeZoneId).Single(),
                DepartmentIds = db.TeamMembers
                    .Where(m => m.UserId == userId)
                    .Join(db.Teams.Where(t => t.IsActive), m => m.TeamId, t => t.Id, (_, t) => t.DepartmentId)
                    .Distinct()
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (access is null || user is null)
        {
            throw new AccessDeniedException("This account is no longer active.");
        }

        var worksInDepartments = access.Roles.Any(role => role is Roles.Agent or Roles.Manager);

        return new TicketViewer(
            userId,
            user.OrganizationId,
            TimeZoneInfo.FindSystemTimeZoneById(user.TimeZoneId),
            access.Roles.Any(role => role is Roles.Admin or Roles.SuperAdmin),
            // A Requester who is listed in a team by mistake must not gain its tickets.
            worksInDepartments ? user.DepartmentIds : [],
            access.Permissions);
    }
}

public static class TicketVisibility
{
    /// <summary>
    /// The one filter that decides which tickets exist for someone. Every read and every write of a ticket
    /// starts from it.
    /// </summary>
    public static IQueryable<Ticket> VisibleTo(this IQueryable<Ticket> tickets, TicketViewer viewer)
    {
        var inOrganization = tickets.Where(t => t.OrganizationId == viewer.OrganizationId && t.DeletedAt == null);

        return viewer.SeesWholeOrganization
            ? inOrganization
            : inOrganization.Where(t => t.RequesterId == viewer.UserId || viewer.DepartmentIds.Contains(t.DepartmentId));
    }

    /// <summary>
    /// Visible tickets of the departments the viewer works in, without what they merely requested elsewhere.
    /// For reports about teams and colleagues, which one's own requests would distort.
    /// </summary>
    public static IQueryable<Ticket> HandledBy(this IQueryable<Ticket> tickets, TicketViewer viewer)
    {
        var visible = tickets.VisibleTo(viewer);

        return viewer.SeesWholeOrganization
            ? visible
            : visible.Where(t => viewer.DepartmentIds.Contains(t.DepartmentId));
    }

    /// <summary>
    /// Visibility of what belongs to a ticket. Internal rows are left out here, in the query, for everyone
    /// who does not work in the ticket's department.
    /// </summary>
    public static IQueryable<T> VisibleTo<T>(this IQueryable<T> content, IQueryable<Ticket> tickets, TicketViewer viewer)
        where T : class, ITicketContent
    {
        var visible = tickets.VisibleTo(viewer);

        return viewer.SeesWholeOrganization
            ? content.Where(c => visible.Any(t => t.Id == c.TicketId))
            : content.Where(c => visible.Any(t =>
                t.Id == c.TicketId && (!c.IsInternal || viewer.DepartmentIds.Contains(t.DepartmentId))));
    }

    /// <summary>
    /// The people for whom <see cref="TicketViewer.WorksIn"/> is true: the same rule, asked from the other
    /// side. For telling people about something, where nobody in particular is looking.
    /// </summary>
    public static IQueryable<ApplicationUser> StaffOf(this IApplicationDbContext db, Guid organizationId, Guid departmentId) =>
        db.ReadersIn(organizationId).Where(u =>
            db.UserRoles.Any(ur => ur.UserId == u.Id
                && db.Roles.Any(r => r.Id == ur.RoleId && (r.Name == Roles.Admin || r.Name == Roles.SuperAdmin)))
            || (db.UserRoles.Any(ur => ur.UserId == u.Id
                    && db.Roles.Any(r => r.Id == ur.RoleId && (r.Name == Roles.Agent || r.Name == Roles.Manager)))
                && db.TeamMembers.Any(m => m.UserId == u.Id
                    && db.Teams.Any(t => t.Id == m.TeamId && t.IsActive && t.DepartmentId == departmentId))));

    /// <summary>Active people of the organisation who may read tickets at all.</summary>
    public static IQueryable<ApplicationUser> ReadersIn(this IApplicationDbContext db, Guid organizationId) =>
        db.Users.Where(u =>
            u.IsActive
            && u.OrganizationId == organizationId
            && db.UserRoles.Any(ur => ur.UserId == u.Id
                && db.RolePermissions.Any(p => p.RoleId == ur.RoleId && p.Permission == Permissions.TicketsRead)));

    /// <summary>Loads a ticket in order to change it, with its tags and open assignment.</summary>
    public static async Task<Ticket> LoadForChangeAsync(
        this IApplicationDbContext db, TicketViewer viewer, Guid ticketId, CancellationToken cancellationToken) =>
        await db.Tickets
            .VisibleTo(viewer)
            .Include(t => t.Tags)
            .Include(t => t.Assignments.Where(a => a.EndedAt == null))
            .SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken)
            ?? throw new NotFoundException();

    /// <summary>
    /// Refuses a change that was based on an older version. Two requests that both pass this check are told
    /// apart by the concurrency token when they save.
    /// </summary>
    public static void EnsureVersion(this Ticket ticket, int version)
    {
        if (ticket.Version != version)
        {
            throw new DbUpdateConcurrencyException($"Version {version} was sent, but the ticket is at {ticket.Version}.");
        }
    }
}
