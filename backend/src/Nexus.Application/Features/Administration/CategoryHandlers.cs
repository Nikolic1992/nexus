using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Knowledge;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Administration;

/// <summary>
/// The categories of each department. One that is no longer active stays on the tickets that have it and
/// cannot be chosen for others.
/// </summary>
public sealed class CategoryHandler(
    IApplicationDbContext db,
    IAdministrationSql sql,
    AccessGuard guard,
    TicketViewerReader viewers,
    ReferenceDataReader references,
    AuditTrail audit)
{
    internal static readonly SortMap<TicketCategory> Sorting = new SortMap<TicketCategory>()
        .Add("name", c => c.Name)
        .Add("isActive", c => c.IsActive)
        .Add("updatedAt", c => c.UpdatedAt);

    public async Task<PagedResult<ManagedCategory>> ListAsync(
        Guid userId, CategoryListQuery query, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.DepartmentsManage, cancellationToken);
        var categories = Own(caller);

        if (query.DepartmentId is { } departmentId)
        {
            categories = categories.Where(c => c.DepartmentId == departmentId);
        }

        if (query.IsActive is { } isActive)
        {
            categories = categories.Where(c => c.IsActive == isActive);
        }

        var page = await ToItems(Sorting.Apply(categories, query.Sort, "name").ThenBy(c => c.Id).TakePage(query))
            .ToListAsync(cancellationToken);

        return new PagedResult<ManagedCategory>(
            page, query.Page, query.PageSize, await categories.CountAsync(cancellationToken));
    }

    public async Task<ManagedCategory> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.DepartmentsManage, cancellationToken);
        return await ToItems(Own(caller).Where(c => c.Id == id)).SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
    }

    public async Task<CategoryImpact> GetImpactAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.DepartmentsManage, cancellationToken);
        var category = await ToItems(Own(caller).Where(c => c.Id == id)).SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return new CategoryImpact(
            category.OpenTickets,
            await db.WorkflowRules.CountAsync(r => r.CategoryId == id, cancellationToken),
            await sql.CountSavedViewsAsync(caller.OrganizationId, SavedViewField.CategoryId, id, cancellationToken),
            await db.Articles.VisibleTo(viewer).CountAsync(a => a.CategoryId == id, cancellationToken));
    }

    public Task<ManagedCategory> CreateAsync(
        Guid userId, CreateInDepartmentRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                if (!await db.Departments.AnyAsync(
                    d => d.Id == request.DepartmentId && d.OrganizationId == caller.OrganizationId && d.IsActive, ct))
                {
                    throw new RequestValidationException("departmentId", "Choose a department from the list.");
                }

                await EnsureNameIsFreeAsync(request.DepartmentId, request.Name, null, ct);
                var category = TicketCategory.Create(request.DepartmentId, request.Name);
                db.TicketCategories.Add(category);
                await AuditAsync(caller, AuditActions.CategoryCreated, category, null, ct);
                return category;
            },
            cancellationToken);

    public Task<ManagedCategory> ReplaceAsync(
        Guid userId, Guid id, NameAndStateRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (caller, ct) =>
            {
                var category = await Own(caller).SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException();
                VersionCheck.Ensure(category.Version, request.Version);
                await EnsureNameIsFreeAsync(category.DepartmentId, request.Name, id, ct);
                var before = await DescribeAsync(category, ct);
                category.Change(request.Name, request.IsActive);
                await AuditAsync(caller, AuditActions.CategoryChanged, category, before, ct);
                return category;
            },
            cancellationToken);

    private async Task<ManagedCategory> SaveAsync(
        Guid userId, Func<Administrator, CancellationToken, Task<TicketCategory>> change, CancellationToken cancellationToken)
    {
        var (item, organizationId) = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var caller = await guard.EnterAsync(userId, Permissions.DepartmentsManage, ct);
                var category = await change(caller, ct);
                await db.SaveChangesAsync(ct);
                return (await ToItems(db.TicketCategories.Where(c => c.Id == category.Id)).SingleAsync(ct), caller.OrganizationId);
            },
            cancellationToken);
        await references.ForgetAsync(organizationId, cancellationToken);
        return item;
    }

    private IQueryable<TicketCategory> Own(Administrator caller) => db.TicketCategories.Where(c =>
        db.Departments.Any(d => d.Id == c.DepartmentId && d.OrganizationId == caller.OrganizationId));

    private async Task EnsureNameIsFreeAsync(Guid departmentId, string name, Guid? ownId, CancellationToken cancellationToken)
    {
        var trimmed = name.Trim();

        if (await db.TicketCategories.AnyAsync(
            c => c.DepartmentId == departmentId && c.Name == trimmed && c.Id != ownId, cancellationToken))
        {
            throw new RequestValidationException("name", "The department already has a category with this name.");
        }
    }

    private async Task AuditAsync(
        Administrator caller, string action, TicketCategory category, AuditFields? before, CancellationToken cancellationToken) =>
        audit.Record(
            caller.OrganizationId, caller.UserId, action, new AuditSubject(AuditEntities.Category, category.Id, category.Name),
            AuditFields.Compare(before, await DescribeAsync(category, cancellationToken)));

    private async Task<AuditFields> DescribeAsync(TicketCategory category, CancellationToken cancellationToken) => new AuditFields()
        .Add("name", category.Name)
        .Add("department", await db.Departments
            .Where(d => d.Id == category.DepartmentId).Select(d => d.Name).SingleAsync(cancellationToken))
        .Add("active", category.IsActive ? "yes" : "no");

    private IQueryable<ManagedCategory> ToItems(IQueryable<TicketCategory> categories)
    {
        var open = db.Tickets.Unfinished().Where(t => t.DeletedAt == null);

        return categories.AsNoTracking().Select(c => new ManagedCategory(
            c.Id,
            c.Name,
            db.Departments.Where(d => d.Id == c.DepartmentId).Select(d => new NamedReference(d.Id, d.Name)).Single(),
            c.IsActive,
            open.Count(t => t.CategoryId == c.Id),
            c.Version,
            c.UpdatedAt));
    }
}
