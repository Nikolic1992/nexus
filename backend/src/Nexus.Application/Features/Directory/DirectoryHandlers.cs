using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Directory;

/// <param name="WorksHere">
/// The caller handles this department's tickets, so forms can offer to assign and schedule one.
/// </param>
public sealed record DepartmentChoice(Guid Id, string Key, string Name, string? Description, bool WorksHere);

public sealed class ReferenceDataHandler(ReferenceDataReader reader, TicketViewerReader viewers)
{
    public async Task<IReadOnlyList<DepartmentChoice>> GetDepartmentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var departments = await reader.GetDepartmentsAsync(viewer.OrganizationId, cancellationToken);
        return [.. departments.Select(d => new DepartmentChoice(d.Id, d.Key, d.Name, d.Description, viewer.WorksIn(d.Id)))];
    }

    public async Task<IReadOnlyList<TeamItem>> GetTeamsAsync(
        Guid userId, Guid? departmentId, CancellationToken cancellationToken)
    {
        var teams = await reader.GetTeamsAsync(await OrganizationAsync(userId, cancellationToken), cancellationToken);
        return departmentId is null ? teams : teams.FindAll(t => t.DepartmentId == departmentId);
    }

    public async Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(
        Guid userId, Guid? departmentId, CancellationToken cancellationToken)
    {
        var categories = await reader.GetCategoriesAsync(await OrganizationAsync(userId, cancellationToken), cancellationToken);
        return departmentId is null ? categories : categories.FindAll(c => c.DepartmentId == departmentId);
    }

    private async Task<Guid> OrganizationAsync(Guid userId, CancellationToken cancellationToken) =>
        (await viewers.GetAsync(userId, cancellationToken)).OrganizationId;
}

/// <summary>Tag suggestions. Only tags on tickets the caller can see, because a tag may name a project or person.</summary>
public sealed class ListTagsHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    private const int MaxTags = 200;

    public async Task<IReadOnlyList<string>> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await db.Tickets
            .VisibleTo(viewer)
            .SelectMany(t => t.Tags)
            .Select(tag => tag.Name)
            .Distinct()
            .OrderBy(name => name)
            .Take(MaxTags)
            .ToListAsync(cancellationToken);
    }
}

/// <summary>
/// The people a ticket can be assigned to. Without a department, those in the departments the caller works
/// in, which is what the list filter offers. With one, that department, so a ticket can be handed over.
/// </summary>
public sealed class ListAssigneesHandler(IApplicationDbContext db, TicketViewerReader viewers, TicketReferences references)
{
    public async Task<IReadOnlyList<PersonReference>> HandleAsync(
        Guid userId, Guid? departmentId, Guid? teamId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        IReadOnlyList<Guid> departments = departmentId is { } id
            ? [id]
            : viewer.SeesWholeOrganization
                ? await db.Departments
                    .Where(d => d.OrganizationId == viewer.OrganizationId)
                    .Select(d => d.Id)
                    .ToListAsync(cancellationToken)
                : viewer.DepartmentIds;

        return await references.AssignableUsers(viewer.OrganizationId, departments, teamId)
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
            .Select(u => new PersonReference(u.Id, u.DisplayName))
            .ToListAsync(cancellationToken);
    }
}

public sealed record RequesterSearch(string? Search);

internal sealed class RequesterSearchValidator : AbstractValidator<RequesterSearch>
{
    public RequesterSearchValidator() => RuleFor(r => r.Search)
        .Cascade(CascadeMode.Stop)
        .Must(text => text?.Trim().Length is >= 2 and <= 100).WithMessage("Enter 2 to 100 characters.")
        .Must(text => ValidationRules.IsPrintable(text!)).WithMessage("Remove control characters.");
}

/// <summary>
/// Finds the person an agent is opening a ticket for. Needs at least two characters and returns a few
/// matches, so it cannot be used to copy the whole directory at once.
/// </summary>
public sealed class SearchRequestersHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    private const int MaxResults = 10;

    public async Task<IReadOnlyList<RequesterReference>> HandleAsync(
        Guid userId, RequesterSearch request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        // Compared in upper case because the stored, normalised address is. EF Core escapes wildcards.
        var text = request.Search!.Trim().ToUpperInvariant();

        return await db.Users
            .Where(u => u.OrganizationId == viewer.OrganizationId && u.IsActive)
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL, where the culture has no meaning.
            .Where(u => u.DisplayName.ToUpper().Contains(text) || u.NormalizedEmail!.Contains(text))
#pragma warning restore CA1304, CA1311, CA1862
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
            .Take(MaxResults)
            .Select(u => new RequesterReference(u.Id, u.DisplayName, u.Email!))
            .ToListAsync(cancellationToken);
    }
}
