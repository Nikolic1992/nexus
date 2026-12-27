using FluentValidation;
using Nexus.Application.Common;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>Repeated values of one filter widen it; different filters narrow each other.</summary>
public sealed record TicketListQuery : IPagedQuery
{
    public const string Me = "me";
    public const string None = "none";

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    /// <summary>Words from the subject or description, or a ticket number.</summary>
    public string? Search { get; init; }

    /// <summary>For example "-priority,dueAt". A minus sign means descending. The default is "-updatedAt".</summary>
    public string? Sort { get; init; }

    public TicketStatus[] Status { get; init; } = [];

    public TicketPriority[] Priority { get; init; } = [];

    public Guid[] DepartmentId { get; init; } = [];

    public Guid[] TeamId { get; init; } = [];

    public Guid[] CategoryId { get; init; } = [];

    /// <summary>"me", "none" or a user's identifier.</summary>
    public string[] Assignee { get; init; } = [];

    /// <summary>"me" or a user's identifier.</summary>
    public string? Requester { get; init; }

    public string[] Tag { get; init; } = [];

    public bool Watching { get; init; }

    /// <summary>Only unfinished tickets whose due date has passed.</summary>
    public bool Overdue { get; init; }

    /// <summary>Only unfinished tickets that fall due within the next seven days.</summary>
    public bool DueSoon { get; init; }

    /// <summary>First day of creation. Days follow the organisation's time zone.</summary>
    public DateOnly? CreatedFrom { get; init; }

    /// <summary>Last day of creation, included.</summary>
    public DateOnly? CreatedTo { get; init; }

    /// <summary>First day of resolution. A reopened ticket counts as not resolved.</summary>
    public DateOnly? ResolvedFrom { get; init; }

    /// <summary>Last day of resolution, included.</summary>
    public DateOnly? ResolvedTo { get; init; }
}

internal sealed class TicketListQueryValidator : AbstractValidator<TicketListQuery>
{
    private const int SearchMaxLength = 200;
    private const int MaxValues = 50;

    public TicketListQueryValidator()
    {
        this.Paged();

        RuleFor(q => q.Search)
            .MaximumLength(SearchMaxLength).WithMessage($"Search for {SearchMaxLength} characters or fewer.")
            .Must(text => text is null || ValidationRules.IsPrintable(text)).WithMessage("Remove control characters.");
        RuleFor(q => q.Sort)
            .Must(TicketSorting.Fields.IsValid)
            .WithMessage($"Sort by up to three of: {string.Join(", ", TicketSorting.Fields.Names)}.");
        RuleFor(q => q.Status).Must(values => Array.TrueForAll(values, Enum.IsDefined)).WithMessage("Unknown status.");
        RuleFor(q => q.Priority).Must(values => Array.TrueForAll(values, Enum.IsDefined)).WithMessage("Unknown priority.");
        RuleFor(q => q.Assignee)
            .Must(values => Array.TrueForAll(values, v => v is TicketListQuery.Me or TicketListQuery.None || Guid.TryParse(v, out _)))
            .WithMessage("Use \"me\", \"none\" or a user's identifier.");
        RuleFor(q => q.Requester)
            .Must(value => value is null or TicketListQuery.Me || Guid.TryParse(value, out _))
            .WithMessage("Use \"me\" or a user's identifier.");
        RuleFor(q => q.Tag)
            .Must(values => Array.TrueForAll(values, v => v is { Length: <= Domain.Entities.Tag.NameMaxLength } && ValidationRules.IsPrintable(v)))
            .WithMessage("Unknown tag.");
        RuleFor(q => q.CreatedFrom).SensibleDate();
        RuleFor(q => q.CreatedTo).SensibleDate();
        RuleFor(q => q.ResolvedFrom).SensibleDate();
        RuleFor(q => q.ResolvedTo).SensibleDate();
        RuleFor(q => q)
            .Must(q => q.Status.Length + q.Priority.Length + q.DepartmentId.Length + q.TeamId.Length
                + q.CategoryId.Length + q.Assignee.Length + q.Tag.Length <= MaxValues)
            .OverridePropertyName("filters")
            .WithMessage($"Use {MaxValues} filter values or fewer.");
    }
}
