using System.Text.Json.Serialization;
using FluentValidation;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Administration;

/// <param name="Teams">Active ones.</param>
/// <param name="People">Active people in those teams.</param>
/// <param name="OpenTickets">Neither resolved nor closed.</param>
public sealed record ManagedDepartment(
    Guid Id,
    string Key,
    string Name,
    string? Description,
    bool IsActive,
    int Teams,
    int People,
    int OpenTickets,
    int Version,
    DateTimeOffset UpdatedAt);

/// <param name="Members">Active people.</param>
public sealed record ManagedTeam(
    Guid Id,
    string Name,
    NamedReference Department,
    bool IsActive,
    int Members,
    int OpenTickets,
    int Version,
    DateTimeOffset UpdatedAt);

public sealed record ManagedCategory(
    Guid Id, string Name, NamedReference Department, bool IsActive, int OpenTickets, int Version, DateTimeOffset UpdatedAt);

/// <param name="Role">The one with the most access.</param>
/// <param name="CountsAsStaff">
/// False for somebody who has no role that works on tickets. The membership then has no effect.
/// </param>
public sealed record TeamMemberItem(Guid Id, string DisplayName, string Email, string? Role, bool IsActive, bool CountsAsStaff);

/// <summary>What a deactivation means, for the warning before it.</summary>
/// <param name="People">Active people who work there.</param>
/// <param name="WorkflowRules">Name the department as a condition and stop working.</param>
/// <param name="SlaPolicies">Made for it. They stay and measure nothing new.</param>
/// <param name="SavedViews">Of anybody, that filter by it. They keep working.</param>
/// <param name="Articles">Help articles that the caller can see. They stay as they are.</param>
/// <param name="Blocker">Why it cannot be deactivated now, or null.</param>
public sealed record DepartmentImpact(
    int OpenTickets, int People, int WorkflowRules, int SlaPolicies, int SavedViews, int Articles, string? Blocker);

/// <param name="PeopleLosingDepartment">Are in no other active team there, and no longer see its tickets.</param>
/// <param name="TicketsReleased">Open tickets of the department that those people have and will lose.</param>
/// <param name="Escalations">Hand tickets to this team and stop working.</param>
public sealed record TeamImpact(
    int OpenTickets,
    int PeopleLosingDepartment,
    int TicketsReleased,
    int WorkflowRules,
    int Escalations,
    int SavedViews,
    string? Blocker);

/// <param name="OpenTickets">Keep the category.</param>
/// <param name="Articles">Help articles that the caller can see. They keep it too.</param>
public sealed record CategoryImpact(int OpenTickets, int WorkflowRules, int SavedViews, int Articles);

/// <summary>What it means when somebody leaves a team.</summary>
/// <param name="LosesDepartment">They are in no other active team there, and no longer see its tickets.</param>
/// <param name="TicketsReleased">Open tickets that go back to the team without an assignee.</param>
public sealed record MemberImpact(bool LosesDepartment, int TicketsReleased);

public sealed record DepartmentListQuery : ManagedListQuery
{
    /// <summary>Leave out for all.</summary>
    public bool? IsActive { get; init; }
}

public sealed record TeamListQuery : ManagedListQuery
{
    public Guid? DepartmentId { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record CategoryListQuery : ManagedListQuery
{
    public Guid? DepartmentId { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record TeamMemberQuery : ManagedListQuery;

/// <param name="Key">Short and permanent, such as "IT".</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateDepartmentRequest(string Key, string Name, string? Description = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DepartmentRequest(string Name, string? Description, bool IsActive, int Version);

/// <summary>For a team or a category. It stays in this department.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateInDepartmentRequest(Guid DepartmentId, string Name);

/// <summary>For a team or a category.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NameAndStateRequest(string Name, bool IsActive, int Version);

internal sealed class DepartmentListQueryValidator : AbstractValidator<DepartmentListQuery>
{
    public DepartmentListQueryValidator() => this.Managed(DepartmentHandler.Sorting);
}

internal sealed class TeamListQueryValidator : AbstractValidator<TeamListQuery>
{
    public TeamListQueryValidator() => this.Managed(TeamHandler.Sorting);
}

internal sealed class CategoryListQueryValidator : AbstractValidator<CategoryListQuery>
{
    public CategoryListQueryValidator() => this.Managed(CategoryHandler.Sorting);
}

internal sealed class TeamMemberQueryValidator : AbstractValidator<TeamMemberQuery>
{
    public TeamMemberQueryValidator() => this.Managed(TeamHandler.MemberSorting);
}

internal sealed class CreateDepartmentRequestValidator : AbstractValidator<CreateDepartmentRequest>
{
    public CreateDepartmentRequestValidator()
    {
        RuleFor(r => r.Key)
            .Cascade(CascadeMode.Stop)
            .Must(key => !string.IsNullOrWhiteSpace(key)).WithMessage("Enter a short code, such as IT.")
            .Must(key => key.Trim().Length <= Department.KeyMaxLength).WithMessage($"Use {Department.KeyMaxLength} characters or fewer.")
            .Must(key => key.Trim().All(char.IsAsciiLetterOrDigit)).WithMessage("Use letters and digits only.");
        RuleFor(r => r.Name).SingleLine(Department.NameMaxLength, "Enter a name.");
        RuleFor(r => r.Description).DepartmentDescription();
    }
}

internal sealed class DepartmentRequestValidator : AbstractValidator<DepartmentRequest>
{
    public DepartmentRequestValidator()
    {
        RuleFor(r => r.Name).SingleLine(Department.NameMaxLength, "Enter a name.");
        RuleFor(r => r.Description).DepartmentDescription();
    }
}

internal sealed class CreateInDepartmentRequestValidator : AbstractValidator<CreateInDepartmentRequest>
{
    public CreateInDepartmentRequestValidator()
    {
        RuleFor(r => r.DepartmentId).NotEmpty().WithMessage("Choose a department.");
        // Teams and categories have the same limit.
        RuleFor(r => r.Name).SingleLine(Team.NameMaxLength, "Enter a name.");
    }
}

internal sealed class NameAndStateRequestValidator : AbstractValidator<NameAndStateRequest>
{
    public NameAndStateRequestValidator() => RuleFor(r => r.Name).SingleLine(Team.NameMaxLength, "Enter a name.");
}

internal static class DirectoryRules
{
    public static IRuleBuilderOptions<T, string?> DepartmentDescription<T>(this IRuleBuilderInitial<T, string?> rule) => rule
        .Cascade(CascadeMode.Stop)
        .Must(text => text is null || text.Trim().Length <= Department.DescriptionMaxLength)
        .WithMessage($"Use {Department.DescriptionMaxLength} characters or fewer.")
        .Must(text => text is null || ValidationRules.IsPrintable(text)).WithMessage("Remove control characters from the text.");
}
