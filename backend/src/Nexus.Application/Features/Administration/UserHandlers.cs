using System.Globalization;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Administration;

/// <param name="Roles">From the most access to the least. NEXUS gives one, but the database allows more.</param>
/// <param name="Teams">Only active ones.</param>
/// <param name="MayChange">Whether the caller has at least the access of this person. Nobody changes their own.</param>
public sealed record UserItem(
    Guid Id,
    string DisplayName,
    string Email,
    IReadOnlyList<string> Roles,
    bool IsActive,
    IReadOnlyList<TeamReference> Teams,
    DateTimeOffset CreatedAt,
    int Version,
    bool MayChange);

public sealed record TeamReference(Guid Id, string Name, string Department);

/// <summary>What hangs on somebody, for the warning before they lose it.</summary>
/// <param name="OpenTickets">Go back to their teams without an assignee.</param>
/// <param name="WorkflowRules">Assign tickets to this person and stop working.</param>
/// <param name="SavedViews">Of anybody, that filter by this person.</param>
/// <param name="IsLastSuperAdmin">Nothing may be taken away then.</param>
public sealed record UserImpact(int OpenTickets, int WorkflowRules, int SavedViews, bool IsLastSuperAdmin);

public sealed record UserQuery : ManagedListQuery
{
    /// <summary>A part of the name or the email address.</summary>
    public string? Search { get; init; }

    public string[] Role { get; init => field = value ?? []; } = [];

    /// <summary>Leave out for everybody.</summary>
    public bool? IsActive { get; init; }
}

/// <summary>Complete: what is left out counts as false or missing, not as unchanged.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserRequest(string Role, bool IsActive, int Version);

internal sealed class UserQueryValidator : AbstractValidator<UserQuery>
{
    public UserQueryValidator()
    {
        this.Managed(UserHandler.Sorting);
        RuleFor(q => q.Search).PersonSearch();
        RuleFor(q => q.Role)
            .Must(values => values.All(RoleRules.Names.Contains)).WithMessage($"Use any of: {string.Join(", ", RoleRules.Names)}.");
    }
}

internal sealed class UserRequestValidator : AbstractValidator<UserRequest>
{
    public UserRequestValidator() => RuleFor(r => r.Role)
        .Must(role => role is not null && RoleRules.Names.Contains(role)).WithMessage("Choose a role from the list.");
}

/// <summary>
/// The people of the organisation, their role, and whether they may sign in. Accounts are neither created nor
/// given a password here: people register themselves and get a role afterwards (ADR 0011).
/// </summary>
public sealed class UserHandler(
    IApplicationDbContext db,
    IAdministrationSql sql,
    AccessGuard guard,
    TicketRelease tickets,
    UserManager<ApplicationUser> userManager,
    ISessionService sessions,
    IUserAccessReader accessReader,
    AuditTrail audit)
{
    internal static readonly SortMap<ApplicationUser> Sorting = new SortMap<ApplicationUser>()
        .Add("name", u => u.DisplayName)
        .Add("email", u => u.Email)
        .Add("isActive", u => u.IsActive)
        .Add("createdAt", u => u.CreatedAt);

    public async Task<PagedResult<UserItem>> ListAsync(Guid userId, UserQuery query, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.UsersManage, cancellationToken);
        var users = db.Users.AsNoTracking().Where(u => u.OrganizationId == caller.OrganizationId).Matching(query.Search);

        if (query.Role.Length > 0)
        {
            users = users.Where(u => db.UserRoles.Any(ur =>
                ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && query.Role.Contains(r.Name!))));
        }

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        var page = await Sorting.Apply(users, query.Sort, "name").ThenBy(u => u.Id).TakePage(query).ToListAsync(cancellationToken);

        return new PagedResult<UserItem>(
            await ToItemsAsync(caller, page, cancellationToken), query.Page, query.PageSize, await users.CountAsync(cancellationToken));
    }

    public async Task<UserItem> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.UsersManage, cancellationToken);
        return (await ToItemsAsync(caller, [await FindAsync(caller, id, cancellationToken)], cancellationToken))[0];
    }

    public async Task<UserImpact> GetImpactAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.UsersManage, cancellationToken);
        var user = await FindAsync(caller, id, cancellationToken);
        var superAdmins = await db.Users
            .Where(u => u.OrganizationId == caller.OrganizationId
                && u.IsActive
                && db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin)))
            .Select(u => u.Id)
            .OrderBy(id => id)
            .Take(2)
            .ToListAsync(cancellationToken);

        return new UserImpact(
            await tickets.AllOf(id).CountAsync(cancellationToken),
            await db.WorkflowRules.CountAsync(r => r.OrganizationId == caller.OrganizationId && r.AssigneeId == id, cancellationToken),
            await sql.CountSavedViewsAsync(caller.OrganizationId, SavedViewField.Assignee, id, cancellationToken),
            superAdmins is [var only] && only == user.Id);
    }

    public async Task<UserItem> ReplaceAsync(Guid userId, Guid id, UserRequest request, CancellationToken cancellationToken)
    {
        var item = await db.ExecuteInTransactionAsync(ct => ChangeAsync(userId, id, request, ct), cancellationToken);

        // After the commit, because the reader has a connection of its own. Tokens that are still in
        // circulation stop working, and the next request on any instance finds the new permissions.
        await accessReader.GetFreshAsync(id, cancellationToken);
        return item;
    }

    private async Task<UserItem> ChangeAsync(Guid userId, Guid id, UserRequest request, CancellationToken cancellationToken)
    {
        var caller = await guard.EnterAsync(userId, Permissions.UsersManage, cancellationToken);
        await FindAsync(caller, id, cancellationToken);

        if (id == userId)
        {
            throw new AccessDeniedException("You cannot change your own access. Ask another administrator.");
        }

        // Whoever is giving this person a ticket finishes first.
        await sql.LockUsersAsync([id], cancellationToken);
        var user = await db.Users.SingleAsync(u => u.Id == id, cancellationToken);
        var held = await db.UserRoles.Where(ur => ur.UserId == id).ToListAsync(cancellationToken);
        var roles = await db.Roles.AsNoTracking().ToListAsync(cancellationToken);
        var heldNames = roles.Where(r => held.Exists(h => h.RoleId == r.Id)).Select(r => r.Name!).ToList();
        AccessGuard.DemandAuthorityOver(caller, await guard.AccessOfAsync(id, cancellationToken));
        var granted = (await guard.RolesAsync(cancellationToken))[request.Role];
        AccessGuard.DemandMayGrant(caller, granted);
        VersionCheck.Ensure(user.Version, request.Version);

        var before = new AuditFields().Add("active", user.IsActive ? "yes" : "no");
        heldNames.ForEach(name => before.Add("role", name));
        var after = new AuditFields().Add("active", request.IsActive ? "yes" : "no").Add("role", request.Role);
        var isDeactivated = user.IsActive && !request.IsActive;
        var wasSuperAdmin = user.IsActive && heldNames.Contains(Roles.SuperAdmin);

        if (!request.IsActive || granted.Reach == AccessReach.Own || !granted.May(Permissions.TicketsUpdate))
        {
            var released = await tickets.ReleaseAsync(tickets.AllOf(id), userId, cancellationToken);
            after.Add("ticketsReleased", released == 0 ? null : released.ToString(CultureInfo.InvariantCulture));
        }

        if (granted.Reach == AccessReach.Own)
        {
            // Otherwise they would be back in their departments as soon as somebody made them an agent again.
            foreach (var membership in await MembershipsAsync(id, cancellationToken))
            {
                before.Add("team", $"{membership.Department}: {membership.Team}");
                db.TeamMembers.Remove(membership.Row);
            }
        }

        if (heldNames is not [var only] || only != request.Role)
        {
            db.UserRoles.RemoveRange(held);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = roles.Single(r => r.Name == request.Role).Id });
        }

        user.Administer(request.IsActive);

        if (isDeactivated)
        {
            // As signing out everywhere does: a new stamp for the access tokens, and no refresh token left.
            if (!(await userManager.UpdateSecurityStampAsync(user)).Succeeded)
            {
                throw new InvalidOperationException("The security stamp could not be changed.");
            }

            await sessions.RevokeAllAsync(id, cancellationToken);
        }

        audit.Record(
            caller.OrganizationId, userId,
            isDeactivated ? AuditActions.UserDeactivated : AuditActions.UserChanged,
            new AuditSubject(AuditEntities.User, id, user.DisplayName),
            AuditFields.Compare(before, after));
        await db.SaveChangesAsync(cancellationToken);

        if (wasSuperAdmin)
        {
            await guard.EnsureSuperAdminRemainsAsync(caller.OrganizationId, cancellationToken);
        }

        return (await ToItemsAsync(caller, [user], cancellationToken))[0];
    }

    private async Task<List<(TeamMember Row, string Team, string Department)>> MembershipsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
            from member in db.TeamMembers
            join team in db.Teams on member.TeamId equals team.Id
            join department in db.Departments on team.DepartmentId equals department.Id
            where member.UserId == userId
            select new { member, Team = team.Name, Department = department.Name })
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(r => (r.member, r.Team, r.Department));
    }

    private async Task<ApplicationUser> FindAsync(Administrator caller, Guid id, CancellationToken cancellationToken) =>
        await db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == id && u.OrganizationId == caller.OrganizationId, cancellationToken)
        ?? throw new NotFoundException();

    private async Task<List<UserItem>> ToItemsAsync(
        Administrator caller, List<ApplicationUser> page, CancellationToken cancellationToken)
    {
        var ids = page.Select(u => u.Id).ToArray();
        var access = await guard.RolesAsync(cancellationToken);
        var roles = (await (
            from held in db.UserRoles
            join role in db.Roles on held.RoleId equals role.Id
            where ids.Contains(held.UserId)
            select new { held.UserId, Name = role.Name! }).ToListAsync(cancellationToken)).ToLookup(r => r.UserId, r => r.Name);
        var teams = (await (
            from member in db.TeamMembers
            join team in db.Teams on member.TeamId equals team.Id
            join department in db.Departments on team.DepartmentId equals department.Id
            where ids.Contains(member.UserId) && team.IsActive
            orderby department.Name, team.Name
            select new { member.UserId, Team = new TeamReference(team.Id, team.Name, department.Name) })
            .ToListAsync(cancellationToken)).ToLookup(t => t.UserId, t => t.Team);

        return [.. page.Select(user =>
        {
            var names = RoleRules.Names.Where(roles[user.Id].Contains).ToList();
            var theirs = Access.Of(names, names.SelectMany(name => access[name].Permissions));

            return new UserItem(
                user.Id, user.DisplayName, user.Email!, names, user.IsActive, [.. teams[user.Id]], user.CreatedAt, user.Version,
                user.Id != caller.UserId && caller.Access.Covers(theirs));
        })];
    }
}
