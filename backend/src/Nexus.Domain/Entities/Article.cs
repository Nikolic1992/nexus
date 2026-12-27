using Nexus.Domain.Common;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Entities;

/// <param name="Body">Markdown. It is shown to other people, so whoever displays it has to treat it as hostile.</param>
/// <param name="DepartmentId">Nothing for an article that concerns the whole organisation.</param>
public sealed record ArticleContent(string Title, string Body, Guid? DepartmentId, Guid? CategoryId, ArticleState State);

/// <summary>
/// An answer that people can find by themselves. The department decides who may change it, never who may read it.
/// </summary>
public sealed class Article : Entity, IAuditable
{
    public const int TitleMaxLength = 160;
    public const int BodyMaxLength = 20_000;

    private Article() { }

    public Guid OrganizationId { get; private set; }

    public string Title { get; private set; } = null!;

    public string Body { get; private set; } = null!;

    public Guid? DepartmentId { get; private set; }

    /// <summary>One of the department's ticket categories.</summary>
    public Guid? CategoryId { get; private set; }

    public ArticleState State { get; private set; }

    /// <summary>Who wrote the first version. Later changes are in the audit log.</summary>
    public Guid AuthorId { get; private set; }

    /// <summary>Since when it can be read. Empty for a draft, also for one that was public before.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>Concurrency token, sent back by clients.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Article Create(Guid organizationId, Guid authorId, ArticleContent content, DateTimeOffset now)
    {
        var article = new Article { OrganizationId = organizationId, AuthorId = authorId };
        article.Change(content, now);
        return article;
    }

    public void Change(ArticleContent content, DateTimeOffset now)
    {
        var title = Guard.Text(content.Title, TitleMaxLength, "article.invalid_title", "Title");
        var body = Guard.Text(content.Body, BodyMaxLength, "article.invalid_body", "Text");

        if (content is { DepartmentId: null, CategoryId: not null })
        {
            throw new DomainException("article.category_without_department", "A category belongs to a department. Choose the department as well.");
        }

        (Title, Body, DepartmentId, CategoryId, State) = (title, body, content.DepartmentId, content.CategoryId, content.State);
        PublishedAt = State == ArticleState.Published ? PublishedAt ?? now : null;
        Version++;
    }
}
