using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Knowledge;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.Application.Features.Administration;

/// <summary>
/// Staff can read about the departments they work in. Changing one needs the permission and a role that sees
/// the whole organisation.
/// </summary>
public sealed class DepartmentHandler(
    IApplicationDbContext db,
    IAdministrationSql sql,
    AccessGuard guard,
    TicketViewerReader viewers,
    ReferenceDataReader references,
    AuditTrail audit)
{
    internal static readonly SortMap<Department> Sorting = new SortMap<Department>()
        .Add("name", d => d.Name)
        .Add("key", d => d.Key)
        .Add("isActive", d => d.IsActive)
        .Add("updatedAt", d => d.UpdatedAt);

    public async Task<PagedResult<ManagedDepartment>> ListAsync(
        Guid userId, DepartmentListQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var departments = db.Departments.VisibleTo(viewer);

        if (query.IsActive is { } isActive)
        {
            departments = departments.Where(d => d.IsActive == isActive);
        }

        var page = await ToItems(Sorting.Apply(departments, query.Sort, "name").ThenBy(d => d.Id).TakePage(query))
            .ToListAsync(cancellationToken);

        return new PagedResult<ManagedDepartment>(
            page, query.Page, query.PageSize, await departments.CountAsync(cancellationToken));
    }

    public async Task<ManagedDepartment> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        return await ToItems(db.Departments.VisibleTo(viewer).Where(d => d.Id == id)).SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
    }

    public async Task<DepartmentImpact> GetImpactAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.DepartmentsManage, cancellationToken);
        var department = await ToItems(db.Departments.Where(d => d.Id == id && d.OrganizationId == caller.OrganizationId))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return new DepartmentImpact(
            department.OpenTickets,
            department.People,
            await db.WorkflowRules.CountAsync(r => r.DepartmentId == id, cancellationToken),
            await db.SlaPolicies.CountAsync(p => p.DepartmentId == id, cancellationToken),
            await sql.CountSavedViewsAsync(caller.OrganizationId, SavedViewField.DepartmentId, id, cancellationToken),
            await db.Articles.VisibleTo(viewer).CountAsync(a => a.DepartmentId == id, cancellationToken),
            await BlockerAsync(caller, id, cancellationToken));
    }

    public Task<ManagedDepartment> CreateAsync(
        Guid userId, CreateDepartmentRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
#pragma warning disable CA1308, CA1304, CA1311 // The stored key is in capitals, and has only ASCII letters.
                var key = request.Key.Trim().ToUpperInvariant();
#pragma warning restore CA1308, CA1304, CA1311

                if (await db.Departments.AnyAsync(d => d.OrganizationId == caller.OrganizationId && d.Key == key, ct))
                {
                    throw new RequestValidationException("key", "There is already a department with this key.");
                }

                await EnsureNameIsFreeAsync(caller, request.Name, null, ct);
                var department = Department.Create(caller.OrganizationId, key, request.Name, request.Description);
                db.Departments.Add(department);
                Audit(caller, AuditActions.DepartmentCreated, department, null);
                return department;
            },
            cancellationToken);

    public Task<ManagedDepartment> ReplaceAsync(
        Guid userId, Guid id, DepartmentRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                // Tickets that are on their way into the department arrive first, and are then counted.
                await sql.LockDepartmentAsync(id, ct);
                var department = await db.Departments
                    .SingleOrDefaultAsync(d => d.Id == id && d.OrganizationId == caller.OrganizationId, ct)
                    ?? throw new NotFoundException();
                VersionCheck.Ensure(department.Version, request.Version);
                await EnsureNameIsFreeAsync(caller, request.Name, id, ct);

                if (department.IsActive && !request.IsActive && await BlockerAsync(caller, id, ct) is { } blocker)
                {
                    throw new DomainException("department.in_use", blocker);
                }

                var before = Describe(department);
                department.Change(request.Name, request.Description, request.IsActive);
                Audit(caller, AuditActions.DepartmentChanged, department, before);
                return department;
            },
            cancellationToken);

    private async Task<ManagedDepartment> SaveAsync(
        Guid userId, Func<Administrator, CancellationToken, Task<Department>> change, CancellationToken cancellationToken)
    {
        var (item, organizationId) = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var caller = await guard.EnterAsync(userId, Permissions.DepartmentsManage, ct);
                var department = await change(caller, ct);
                await db.SaveChangesAsync(ct);
                return (await ToItems(db.Departments.Where(d => d.Id == department.Id)).SingleAsync(ct), caller.OrganizationId);
            },
            cancellationToken);
        await references.ForgetAsync(organizationId, cancellationToken);
        return item;
    }

    /// <summary>
    /// Open tickets of a department that nobody can choose any more could not be given to anybody. Whoever
    /// closes a department moves its work first.
    /// </summary>
    private async Task<string?> BlockerAsync(Administrator caller, Guid id, CancellationToken cancellationToken)
    {
        var open = await db.Tickets.Unfinished().CountAsync(t => t.DepartmentId == id && t.DeletedAt == null, cancellationToken);

        if (open > 0)
        {
            return $"The department still has {Words.Count(open, "open ticket")}. Move them to another department or resolve them first.";
        }

        return await db.Departments.AnyAsync(
            d => d.OrganizationId == caller.OrganizationId && d.IsActive && d.Id != id, cancellationToken)
            ? null
            : "This is the last active department. Without one, nobody could open a ticket.";
    }

    private async Task EnsureNameIsFreeAsync(Administrator caller, string name, Guid? ownId, CancellationToken cancellationToken)
    {
        var trimmed = name.Trim();

        if (await db.Departments.AnyAsync(
            d => d.OrganizationId == caller.OrganizationId && d.Name == trimmed && d.Id != ownId, cancellationToken))
        {
            throw new RequestValidationException("name", "There is already a department with this name.");
        }
    }

    private void Audit(Administrator caller, string action, Department department, AuditFields? before) => audit.Record(
        caller.OrganizationId, caller.UserId, action, new AuditSubject(AuditEntities.Department, department.Id, department.Name),
        AuditFields.Compare(before, Describe(department)));

    private static AuditFields Describe(Department department) => new AuditFields()
        .Add("key", department.Key)
        .Add("name", department.Name)
        .Add("description", department.Description)
        .Add("active", department.IsActive ? "yes" : "no");

    private IQueryable<ManagedDepartment> ToItems(IQueryable<Department> departments)
    {
        var open = db.Tickets.Unfinished().Where(t => t.DeletedAt == null);

        return departments.AsNoTracking().Select(d => new ManagedDepartment(
            d.Id,
            d.Key,
            d.Name,
            d.Description,
            d.IsActive,
            db.Teams.Count(t => t.DepartmentId == d.Id && t.IsActive),
            db.Users.Count(u => u.IsActive && db.TeamMembers.Any(m => m.UserId == u.Id
                && db.Teams.Any(t => t.Id == m.TeamId && t.DepartmentId == d.Id && t.IsActive))),
            open.Count(t => t.DepartmentId == d.Id),
            d.Version,
            d.UpdatedAt));
    }
}

internal static class DirectoryVisibility
{
    /// <summary>All departments for those who see the whole organisation, otherwise the ones they work in.</summary>
    public static IQueryable<Department> VisibleTo(this IQueryable<Department> departments, TicketViewer viewer)
    {
        var own = departments.Where(d => d.OrganizationId == viewer.OrganizationId);
        return viewer.SeesWholeOrganization ? own : own.Where(d => viewer.DepartmentIds.Contains(d.Id));
    }
}

internal static class Words
{
    public static string Count(int number, string thing) => number == 1 ? $"1 {thing}" : $"{number:N0} {thing}s";
}
