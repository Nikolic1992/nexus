using System.Text.Json.Serialization;
using FluentValidation;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Knowledge;

/// <param name="Department">Null for an article that concerns the whole organisation.</param>
/// <param name="PublishedAt">Null for a draft.</param>
/// <param name="MayChange">Whether the caller can change or delete it.</param>
public sealed record ArticleListItem(
    Guid Id,
    string Title,
    NamedReference? Department,
    NamedReference? Category,
    ArticleState State,
    PersonReference Author,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    bool MayChange);

/// <param name="Body">Markdown as somebody typed it. Never show it as HTML without removing what is not allowed.</param>
/// <param name="Department">Null for an article that concerns the whole organisation.</param>
/// <param name="Author">Who wrote the first version.</param>
/// <param name="PublishedAt">Null for a draft.</param>
/// <param name="MayChange">Whether the caller can change or delete it.</param>
public sealed record ArticleDetail(
    Guid Id,
    string Title,
    string Body,
    NamedReference? Department,
    NamedReference? Category,
    ArticleState State,
    PersonReference Author,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    bool MayChange);

public sealed record ArticleSuggestion(Guid Id, string Title);

/// <summary>What the caller may do before there is an article to ask about.</summary>
/// <param name="Write">They can write articles for at least one department.</param>
/// <param name="WriteForEverybody">They can write articles without a department.</param>
public sealed record ArticleAbilities(bool Write, bool WriteForEverybody);

public sealed record ArticleListQuery : ManagedListQuery
{
    /// <summary>For articles that concern the whole organisation.</summary>
    public const string None = "none";

    public string? Search { get; init; }

    /// <summary>Identifiers, or "none".</summary>
    public string[] DepartmentId { get; init => field = value ?? []; } = [];

    public Guid[] CategoryId { get; init => field = value ?? []; } = [];

    /// <summary>Drafts are listed only for people who can change them.</summary>
    public ArticleState[] State { get; init => field = value ?? []; } = [];
}

public sealed record ArticleSuggestionQuery
{
    /// <summary>What somebody has written so far as the subject of a ticket.</summary>
    public string? Subject { get; init; }
}

/// <param name="Body">Markdown.</param>
/// <param name="DepartmentId">Leave out for an article that concerns the whole organisation.</param>
/// <param name="CategoryId">One of the department's categories.</param>
/// <param name="Version">Of the article that the change is based on. Ignored when creating one.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArticleRequest(
    string Title, string Body, Guid? DepartmentId, Guid? CategoryId, ArticleState? State, int Version = 0);

internal sealed class ArticleListQueryValidator : AbstractValidator<ArticleListQuery>
{
    public ArticleListQueryValidator()
    {
        this.Managed(ArticleHandler.Sorting);
        RuleFor(q => q.Search)
            .Cascade(CascadeMode.Stop)
            .Must(text => text is null || text.Trim().Length <= 100).WithMessage("Use 100 characters or fewer.")
            .Must(text => text is null || ValidationRules.IsPrintable(text)).WithMessage("Remove control characters.");
        RuleFor(q => q.DepartmentId)
            .Must(values => values.All(v => v == ArticleListQuery.None || Guid.TryParse(v, out _)))
            .WithMessage("Use identifiers or \"none\".");
        RuleFor(q => q.State)
            .Must(values => values.All(Enum.IsDefined)).WithMessage("Use Draft or Published.");
    }
}

internal sealed class ArticleSuggestionQueryValidator : AbstractValidator<ArticleSuggestionQuery>
{
    public ArticleSuggestionQueryValidator() => RuleFor(q => q.Subject)
        .Cascade(CascadeMode.Stop)
        .Must(text => text is null || text.Trim().Length <= Ticket.SubjectMaxLength).WithMessage($"Use {Ticket.SubjectMaxLength} characters or fewer.")
        .Must(text => text is null || ValidationRules.IsPrintable(text)).WithMessage("Remove control characters.");
}

internal sealed class ArticleRequestValidator : AbstractValidator<ArticleRequest>
{
    public ArticleRequestValidator()
    {
        RuleFor(r => r.Title).SingleLine(Article.TitleMaxLength, "Enter a title.");
        RuleFor(r => r.Body).MultiLine(Article.BodyMaxLength, "Write the article.");
        RuleFor(r => r.CategoryId)
            .Null().WithMessage("Choose the department of this category as well.").When(r => r.DepartmentId is null);
        // Required, because a forgotten one would take a published article offline.
        RuleFor(r => r.State)
            .Must(state => state is { } value && Enum.IsDefined(value)).WithMessage("Use Draft or Published.");
    }
}
