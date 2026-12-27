using System.Text.Json.Serialization;
using FluentValidation;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// The filters of the ticket list. Whatever works on "the tickets in this view" takes the same ones: the
/// list, the export, bulk changes and saved views. Repeated values of one filter widen it; different
/// filters narrow each other.
/// </summary>
/// <remarks>
/// In a body, an unknown name is refused like an unknown parameter of the address: ignoring a misspelt
/// filter would select more tickets than the caller meant.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record TicketCriteria
{
    public const string Me = "me";
    public const string None = "none";

    /// <summary>Words from the subject or description, or a ticket number.</summary>
    public string? Search { get; init; }

    // A body can say "status": null, which means the same as leaving it out.
    public TicketStatus[] Status { get; init => field = value ?? []; } = [];

    public TicketPriority[] Priority { get; init => field = value ?? []; } = [];

    public Guid[] DepartmentId { get; init => field = value ?? []; } = [];

    /// <summary>"none" or a team's identifier.</summary>
    public string[] TeamId { get; init => field = value ?? []; } = [];

    public Guid[] CategoryId { get; init => field = value ?? []; } = [];

    /// <summary>"me", "none" or a user's identifier.</summary>
    public string[] Assignee { get; init => field = value ?? []; } = [];

    /// <summary>"me" or a user's identifier.</summary>
    public string? Requester { get; init; }

    public string[] Tag { get; init => field = value ?? []; } = [];

    public bool Watching { get; init; }

    /// <summary>Only unfinished tickets whose due date has passed.</summary>
    public bool Overdue { get; init; }

    /// <summary>Only unfinished tickets that fall due within the next seven days.</summary>
    public bool DueSoon { get; init; }

    /// <summary>
    /// How unfinished tickets stand with their SLA targets. Finds only tickets of the departments the caller
    /// works in, because nobody else learns about targets.
    /// </summary>
    public SlaState[] Sla { get; init => field = value ?? []; } = [];

    /// <summary>First day of creation. Days follow the organisation's time zone.</summary>
    public DateOnly? CreatedFrom { get; init; }

    /// <summary>Last day of creation, included.</summary>
    public DateOnly? CreatedTo { get; init; }

    /// <summary>First day of resolution. A reopened ticket counts as not resolved.</summary>
    public DateOnly? ResolvedFrom { get; init; }

    /// <summary>Last day of resolution, included.</summary>
    public DateOnly? ResolvedTo { get; init; }
}

public sealed record TicketListQuery : TicketCriteria, IPagedQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    /// <summary>For example "-priority,dueAt". A minus sign means descending. The default is "-updatedAt".</summary>
    public string? Sort { get; init; }
}

internal sealed class TicketListQueryValidator : AbstractValidator<TicketListQuery>
{
    public TicketListQueryValidator()
    {
        this.Paged();
        Include(new TicketCriteriaValidator());
        RuleFor(q => q.Sort).TicketSort();
    }
}

internal sealed class TicketCriteriaValidator : AbstractValidator<TicketCriteria>
{
    private const int SearchMaxLength = 200;
    private const int MaxValues = 50;

    public TicketCriteriaValidator()
    {
        RuleFor(q => q.Search)
            .MaximumLength(SearchMaxLength).WithMessage($"Search for {SearchMaxLength} characters or fewer.")
            .Must(text => text is null || ValidationRules.IsPrintable(text)).WithMessage("Remove control characters.");
        RuleFor(q => q.Status).Must(values => Array.TrueForAll(values, Enum.IsDefined)).WithMessage("Unknown status.");
        RuleFor(q => q.Priority).Must(values => Array.TrueForAll(values, Enum.IsDefined)).WithMessage("Unknown priority.");
        RuleFor(q => q.Sla).Must(values => Array.TrueForAll(values, Enum.IsDefined)).WithMessage("Unknown SLA state.");
        RuleFor(q => q.TeamId)
            .Must(values => Array.TrueForAll(values, v => v is TicketCriteria.None || Guid.TryParse(v, out _)))
            .WithMessage("Use \"none\" or a team's identifier.");
        RuleFor(q => q.Assignee)
            .Must(values => Array.TrueForAll(values, v => v is TicketCriteria.Me or TicketCriteria.None || Guid.TryParse(v, out _)))
            .WithMessage("Use \"me\", \"none\" or a user's identifier.");
        RuleFor(q => q.Requester)
            .Must(value => value is null or TicketCriteria.Me || Guid.TryParse(value, out _))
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
                + q.CategoryId.Length + q.Assignee.Length + q.Tag.Length + q.Sla.Length <= MaxValues)
            .OverridePropertyName("filters")
            .WithMessage($"Use {MaxValues} filter values or fewer.");
    }
}
