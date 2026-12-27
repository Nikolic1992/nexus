using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.Application.Features.Administration;

/// <summary>
/// Teams and who is in them. Membership decides which tickets an agent sees, so every change to it is a
/// change of access.
/// </summary>
public sealed class TeamHandler(
    IApplicationDbContext db,
    IAdministrationSql sql,
    AccessGuard guard,
    TicketRelease tickets,
    TicketViewerReader viewers,
    ReferenceDataReader references,
    AuditTrail audit)
{
    internal static readonly SortMap<Team> Sorting = new SortMap<Team>()
        .Add("name", t => t.Name)
        .Add("isActive", t => t.IsActive)
        .Add("updatedAt", t => t.UpdatedAt);

    internal static readonly SortMap<ApplicationUser> MemberSorting = new SortMap<ApplicationUser>()
        .Add("name", u => u.DisplayName)
        .Add("email", u => u.Email)
        .Add("isActive", u => u.IsActive);

    public async Task<PagedResult<ManagedTeam>> ListAsync(Guid userId, TeamListQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var teams = VisibleTeams(viewer);

        if (query.DepartmentId is { } departmentId)
        {
            teams = teams.Where(t => t.DepartmentId == departmentId);
        }

        if (query.IsActive is { } isActive)
        {
            teams = teams.Where(t => t.IsActive == isActive);
        }

        var page = await ToItems(Sorting.Apply(teams, query.Sort, "name").ThenBy(t => t.Id).TakePage(query))
            .ToListAsync(cancellationToken);

        return new PagedResult<ManagedTeam>(page, query.Page, query.PageSize, await teams.CountAsync(cancellationToken));
    }

    public async Task<ManagedTeam> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        return await ToItems(VisibleTeams(viewer).Where(t => t.Id == id)).SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
    }

    public async Task<PagedResult<TeamMemberItem>> ListMembersAsync(
        Guid userId, Guid id, TeamMemberQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        if (!await VisibleTeams(viewer).AnyAsync(t => t.Id == id, cancellationToken))
        {
            throw new NotFoundException();
        }

        var members = db.Users.AsNoTracking().Where(u => db.TeamMembers.Any(m => m.TeamId == id && m.UserId == u.Id));
        var page = await MemberSorting.Apply(members, query.Sort, "name")
            .ThenBy(u => u.Id)
            .TakePage(query)
            .Select(u => new
            {
                u.Id,
                u.DisplayName,
                Email = u.Email!,
                u.IsActive,
                Roles = db.UserRoles.Where(ur => ur.UserId == u.Id)
                    .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!).ToList(),
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<TeamMemberItem>(
            [.. page.Select(u => new TeamMemberItem(
                u.Id, u.DisplayName, u.Email, RoleRules.Names.FirstOrDefault(u.Roles.Contains), u.IsActive,
                u.IsActive && u.Roles.Exists(role => RoleRules.ReachOf(role) != AccessReach.Own)))],
            query.Page,
            query.PageSize,
            await members.CountAsync(cancellationToken));
    }

    public async Task<TeamImpact> GetImpactAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.DepartmentsManage, cancellationToken);
        var team = await FindAsync(caller, id, cancellationToken);

        return new TeamImpact(
            await OpenIn(id).CountAsync(cancellationToken),
            await OnlyHere(team).CountAsync(cancellationToken),
            // Those in the team itself have to be moved before.
            await tickets.LostWithTeam(team, null).CountAsync(t => t.TeamId == null, cancellationToken),
            await db.WorkflowRules.CountAsync(r => r.TeamId == id, cancellationToken),
            await db.SlaPolicies.SelectMany(p => p.Escalations).CountAsync(e => e.TeamId == id, cancellationToken),
            await sql.CountSavedViewsAsync(caller.OrganizationId, SavedViewField.TeamId, id, cancellationToken),
            await BlockerAsync(team, cancellationToken));
    }

    public async Task<MemberImpact> GetMemberImpactAsync(Guid userId, Guid id, Guid memberId, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.DepartmentsManage, cancellationToken);
        var team = await FindAsync(caller, id, cancellationToken);

        if (!await db.TeamMembers.AnyAsync(m => m.TeamId == id && m.UserId == memberId, cancellationToken))
        {
            throw new NotFoundException();
        }

        return new MemberImpact(
            await OnlyHere(team).AnyAsync(u => u.Id == memberId, cancellationToken),
            await tickets.LostWithTeam(team, memberId).CountAsync(cancellationToken));
    }

    public Task<ManagedTeam> CreateAsync(Guid userId, CreateInDepartmentRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                var departmentId = await ActiveDepartmentAsync(caller, request.DepartmentId, ct);
                await EnsureNameIsFreeAsync(departmentId, request.Name, null, ct);
                var team = Team.Create(departmentId, request.Name);
                db.Teams.Add(team);
                await AuditAsync(caller, AuditActions.TeamCreated, team, null, ct);
                return team;
            },
            cancellationToken);

    public Task<ManagedTeam> ReplaceAsync(
        Guid userId, Guid id, NameAndStateRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                var team = await FindAsync(caller, id, ct);
                await sql.LockTeamAsync(id, ct);
                VersionCheck.Ensure(team.Version, request.Version);
                await EnsureNameIsFreeAsync(team.DepartmentId, request.Name, id, ct);
                var before = await DescribeAsync(team, null, ct);
                int? released = null;

                if (team.IsActive && !request.IsActive)
                {
                    if (await BlockerAsync(team, ct) is { } blocker)
                    {
                        throw new DomainException("team.in_use", blocker);
                    }

                    var members = await db.TeamMembers.Where(m => m.TeamId == id).Select(m => m.UserId).ToListAsync(ct);
                    await sql.LockUsersAsync(members, ct);
                    released = await tickets.ReleaseAsync(tickets.LostWithTeam(team, null), userId, ct);
                }

                team.Change(request.Name, request.IsActive);
                await AuditAsync(caller, AuditActions.TeamChanged, team, before, ct, released);
                return team;
            },
            cancellationToken);

    /// <summary>Adding somebody who is in the team already changes nothing.</summary>
    public Task<ManagedTeam> AddMemberAsync(Guid userId, Guid id, Guid memberId, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                var team = await FindAsync(caller, id, ct);
                var person = await FindPersonAsync(caller, memberId, ct);
                var access = await guard.AccessOfAsync(memberId, ct);
                AccessGuard.DemandAuthorityOver(caller, access);

                if (await db.TeamMembers.AnyAsync(m => m.TeamId == id && m.UserId == memberId, ct))
                {
                    return team;
                }

                if (!team.IsActive)
                {
                    throw new DomainException("team.inactive", "This team is not active. Activate it before adding people.");
                }

                if (!person.IsActive || access.Reach == AccessReach.Own)
                {
                    // The membership would have no effect, and would come alive unnoticed with a later role.
                    throw new DomainException(
                        "team.not_staff",
                        $"{person.DisplayName} {(person.IsActive ? "is a requester" : "is deactivated")}. Give them a role that works on tickets first.");
                }

                db.TeamMembers.Add(TeamMember.Create(id, memberId));
                RecordMember(caller, AuditActions.TeamMemberAdded, team, new AuditChange("member", null, person.DisplayName));
                return team;
            },
            cancellationToken);

    /// <summary>Open tickets that the person can no longer work on go back to the team.</summary>
    public Task<ManagedTeam> RemoveMemberAsync(Guid userId, Guid id, Guid memberId, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                var team = await FindAsync(caller, id, ct);
                var person = await FindPersonAsync(caller, memberId, ct);
                AccessGuard.DemandAuthorityOver(caller, await guard.AccessOfAsync(memberId, ct));
                await sql.LockUsersAsync([memberId], ct);

                if (await db.TeamMembers.SingleOrDefaultAsync(m => m.TeamId == id && m.UserId == memberId, ct) is not { } membership)
                {
                    return team;
                }

                var released = await tickets.ReleaseAsync(tickets.LostWithTeam(team, memberId), userId, ct);
                db.TeamMembers.Remove(membership);
                RecordMember(
                    caller, AuditActions.TeamMemberRemoved, team,
                    [new AuditChange("member", person.DisplayName, null), .. Released(released)]);
                return team;
            },
            cancellationToken);

    private void RecordMember(Administrator caller, string action, Team team, params IReadOnlyList<AuditChange> changes) =>
        audit.Record(caller.OrganizationId, caller.UserId, action, new AuditSubject(AuditEntities.Team, team.Id, team.Name), changes);

    private static IEnumerable<AuditChange> Released(int count) => count == 0
        ? []
        : [new AuditChange("ticketsReleased", null, count.ToString(CultureInfo.InvariantCulture))];

    private async Task<ManagedTeam> SaveAsync(
        Guid userId, Func<Administrator, CancellationToken, Task<Team>> change, CancellationToken cancellationToken)
    {
        var (item, organizationId) = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var caller = await guard.EnterAsync(userId, Permissions.DepartmentsManage, ct);
                var team = await change(caller, ct);
                await db.SaveChangesAsync(ct);
                return (await ToItems(db.Teams.Where(t => t.Id == team.Id)).SingleAsync(ct), caller.OrganizationId);
            },
            cancellationToken);
        await references.ForgetAsync(organizationId, cancellationToken);
        return item;
    }

    private IQueryable<Team> VisibleTeams(TicketViewer viewer)
    {
        var departments = db.Departments.VisibleTo(viewer);
        return db.Teams.Where(t => departments.Any(d => d.Id == t.DepartmentId));
    }

    private IQueryable<Ticket> OpenIn(Guid teamId) =>
        db.Tickets.Unfinished().Where(t => t.TeamId == teamId && t.DeletedAt == null);

    /// <summary>
    /// Active agents and managers who see the department's tickets only through this team. Administrators see
    /// all tickets in any case.
    /// </summary>
    private IQueryable<ApplicationUser> OnlyHere(Team team)
    {
        var (teamId, departmentId) = (team.Id, team.DepartmentId);

        return db.Users.Where(u =>
            u.IsActive
            && db.TeamMembers.Any(m => m.TeamId == teamId && m.UserId == u.Id)
            && !db.TeamMembers.Any(m => m.UserId == u.Id && m.TeamId != teamId
                && db.Teams.Any(t => t.Id == m.TeamId && t.IsActive && t.DepartmentId == departmentId))
            && !db.UserRoles.Any(ur => ur.UserId == u.Id
                && db.Roles.Any(r => r.Id == ur.RoleId && (r.Name == Roles.Admin || r.Name == Roles.SuperAdmin))));
    }

    private async Task<string?> BlockerAsync(Team team, CancellationToken cancellationToken)
    {
        var open = await OpenIn(team.Id).CountAsync(cancellationToken);

        if (open > 0)
        {
            return $"The team still has {Words.Count(open, "open ticket")}. Give them to another team or resolve them first.";
        }

        var others = await db.Teams.AnyAsync(
            t => t.DepartmentId == team.DepartmentId && t.IsActive && t.Id != team.Id, cancellationToken);
        var left = others ? 0 : await db.Tickets.Unfinished()
            .CountAsync(t => t.DepartmentId == team.DepartmentId && t.DeletedAt == null, cancellationToken);

        // Only administrators could still see those.
        return left == 0
            ? null
            : $"This is the last active team of a department with {Words.Count(left, "open ticket")}, which its agents would no longer see.";
    }

    private async Task<Guid> ActiveDepartmentAsync(Administrator caller, Guid id, CancellationToken cancellationToken) =>
        await db.Departments.AnyAsync(d => d.Id == id && d.OrganizationId == caller.OrganizationId && d.IsActive, cancellationToken)
            ? id
            : throw new RequestValidationException("departmentId", "Choose a department from the list.");

    private async Task<Team> FindAsync(Administrator caller, Guid id, CancellationToken cancellationToken) =>
        await db.Teams.SingleOrDefaultAsync(
            t => t.Id == id && db.Departments.Any(d => d.Id == t.DepartmentId && d.OrganizationId == caller.OrganizationId),
            cancellationToken)
        ?? throw new NotFoundException();

    private async Task<ApplicationUser> FindPersonAsync(Administrator caller, Guid id, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == id && u.OrganizationId == caller.OrganizationId, cancellationToken)
        ?? throw new NotFoundException();

    private async Task EnsureNameIsFreeAsync(Guid departmentId, string name, Guid? ownId, CancellationToken cancellationToken)
    {
        var trimmed = name.Trim();

        if (await db.Teams.AnyAsync(t => t.DepartmentId == departmentId && t.Name == trimmed && t.Id != ownId, cancellationToken))
        {
            throw new RequestValidationException("name", "The department already has a team with this name.");
        }
    }

    private async Task AuditAsync(
        Administrator caller, string action, Team team, AuditFields? before, CancellationToken cancellationToken, int? released = null) =>
        audit.Record(
            caller.OrganizationId, caller.UserId, action, new AuditSubject(AuditEntities.Team, team.Id, team.Name),
            AuditFields.Compare(before, await DescribeAsync(team, released, cancellationToken)));

    private async Task<AuditFields> DescribeAsync(Team team, int? released, CancellationToken cancellationToken) => new AuditFields()
        .Add("name", team.Name)
        .Add("department", await db.Departments.Where(d => d.Id == team.DepartmentId).Select(d => d.Name).SingleAsync(cancellationToken))
        .Add("active", team.IsActive ? "yes" : "no")
        .Add("ticketsReleased", released is null or 0 ? null : released.Value.ToString(CultureInfo.InvariantCulture));

    private IQueryable<ManagedTeam> ToItems(IQueryable<Team> teams)
    {
        var open = db.Tickets.Unfinished().Where(t => t.DeletedAt == null);

        return teams.AsNoTracking().Select(team => new ManagedTeam(
            team.Id,
            team.Name,
            db.Departments.Where(d => d.Id == team.DepartmentId).Select(d => new NamedReference(d.Id, d.Name)).Single(),
            team.IsActive,
            db.Users.Count(u => u.IsActive && db.TeamMembers.Any(m => m.TeamId == team.Id && m.UserId == u.Id)),
            open.Count(t => t.TeamId == team.Id),
            team.Version,
            team.UpdatedAt));
    }
}
