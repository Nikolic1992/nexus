using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Knowledge;

/// <summary>
/// The Knowledge Base: answers that staff write and everybody can find. <see cref="ArticleAccess"/> decides who
/// sees and changes what.
/// </summary>
public sealed class ArticleHandler(
    IApplicationDbContext db, IArticleSql sql, TicketViewerReader viewers, AuditTrail audit, TimeProvider timeProvider)
{
    private const int MaxSuggestions = 3;

    internal static readonly SortMap<Article> Sorting = new SortMap<Article>()
        .Add("title", a => a.Title)
        .Add("state", a => a.State)
        .Add("updatedAt", a => a.UpdatedAt);

    /// <summary>Without a chosen order, the best answers to a search come first, and otherwise the latest.</summary>
    public async Task<PagedResult<ArticleListItem>> ListAsync(
        Guid userId, ArticleListQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var articles = Filter(viewer, query);
        var ordered = !string.IsNullOrWhiteSpace(query.Search) && string.IsNullOrWhiteSpace(query.Sort)
            ? sql.ByRelevance(articles, query.Search)
            : Sorting.Apply(articles, query.Sort, "-updatedAt");
        var page = await ordered
            .ThenBy(a => a.Id)
            .TakePage(query)
            .Select(a => new
            {
                a.Id,
                a.Title,
                a.DepartmentId,
                Department = db.Departments.Where(d => d.Id == a.DepartmentId).Select(d => d.Name).SingleOrDefault(),
                a.CategoryId,
                Category = db.TicketCategories.Where(c => c.Id == a.CategoryId).Select(c => c.Name).SingleOrDefault(),
                a.State,
                Author = db.Users.Where(u => u.Id == a.AuthorId).Select(u => new PersonReference(u.Id, u.DisplayName)).Single(),
                a.PublishedAt,
                a.UpdatedAt,
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<ArticleListItem>(
            [.. page.Select(a => new ArticleListItem(
                a.Id, a.Title, Reference(a.DepartmentId, a.Department), Reference(a.CategoryId, a.Category), a.State, a.Author,
                a.PublishedAt, a.UpdatedAt, viewer.MayWriteFor(a.DepartmentId)))],
            query.Page,
            query.PageSize,
            await articles.CountAsync(cancellationToken));
    }

    public async Task<ArticleDetail> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        return await ReadAsync(viewer, id, cancellationToken);
    }

    /// <summary>
    /// Published articles that may answer what somebody is about to ask. Drafts are left out for their writers
    /// too: they are looking for an answer here, not for unfinished work.
    /// </summary>
    public async Task<IReadOnlyList<ArticleSuggestion>> SuggestAsync(
        Guid userId, ArticleSuggestionQuery query, CancellationToken cancellationToken)
    {
        var words = SubjectWords.Of(query.Subject ?? "");

        if (words.Count == 0)
        {
            return [];
        }

        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var published = db.Articles.AsNoTracking().VisibleTo(viewer).Where(a => a.State == ArticleState.Published);

        return await sql.About(published, words)
            .ThenBy(a => a.Id)
            .Take(MaxSuggestions)
            .Select(a => new ArticleSuggestion(a.Id, a.Title))
            .ToListAsync(cancellationToken);
    }

    public async Task<ArticleAbilities> GetAbilitiesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var writesForEverybody = viewer.MayWriteFor(null);
        return new ArticleAbilities(writesForEverybody || viewer.DepartmentIds.Any(id => viewer.MayWriteFor(id)), writesForEverybody);
    }

    public Task<ArticleDetail> CreateAsync(Guid userId, ArticleRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (viewer, ct) =>
            {
                await CheckPlacementAsync(viewer, request, null, ct);
                var article = Article.Create(viewer.OrganizationId, userId, ToContent(request), timeProvider.GetUtcNow());
                db.Articles.Add(article);
                Audit(viewer, AuditActions.ArticleCreated, article, null, await DescribeAsync(article, ct));
                return article.Id;
            },
            cancellationToken);

    public Task<ArticleDetail> ReplaceAsync(
        Guid userId, Guid id, ArticleRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            async (viewer, ct) =>
            {
                var article = await LoadForChangeAsync(viewer, id, request.Version, ct);
                await CheckPlacementAsync(viewer, request, article, ct);
                var (before, body) = (await DescribeAsync(article, ct), article.Body);
                article.Change(ToContent(request), timeProvider.GetUtcNow());
                Audit(viewer, AuditActions.ArticleChanged, article, before, await DescribeAsync(article, ct), isRewritten: article.Body != body);
                return article.Id;
            },
            cancellationToken);

    /// <summary>For good. To take an article offline and keep it, make it a draft again.</summary>
    public async Task DeleteAsync(Guid userId, Guid id, int version, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var article = await LoadForChangeAsync(viewer, id, version, ct);
                Audit(viewer, AuditActions.ArticleDeleted, article, await DescribeAsync(article, ct), null);
                db.Articles.Remove(article);
                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);
    }

    private IQueryable<Article> Filter(TicketViewer viewer, ArticleListQuery query)
    {
        var articles = db.Articles.AsNoTracking().VisibleTo(viewer);

        if (query.DepartmentId.Length > 0)
        {
            var includeNone = query.DepartmentId.Contains(ArticleListQuery.None);
            var departments = query.DepartmentId.Where(v => v != ArticleListQuery.None).Select(Guid.Parse).ToArray();
            articles = articles.Where(a =>
                (includeNone && a.DepartmentId == null) || (a.DepartmentId != null && departments.Contains(a.DepartmentId.Value)));
        }

        if (query.CategoryId.Length > 0)
        {
            articles = articles.Where(a => a.CategoryId != null && query.CategoryId.Contains(a.CategoryId.Value));
        }

        if (query.State.Length > 0)
        {
            articles = articles.Where(a => query.State.Contains(a.State));
        }

        return string.IsNullOrWhiteSpace(query.Search) ? articles : sql.Search(articles, query.Search);
    }

    private async Task<ArticleDetail> SaveAsync(
        Guid userId, Func<TicketViewer, CancellationToken, Task<Guid>> change, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var id = await change(viewer, ct);
                await db.SaveChangesAsync(ct);
                return await ReadAsync(viewer, id, ct);
            },
            cancellationToken);
    }

    /// <summary>
    /// Missing for those who may not know of it, refused for those who may only read it, and a conflict when it
    /// has changed since.
    /// </summary>
    private async Task<Article> LoadForChangeAsync(TicketViewer viewer, Guid id, int version, CancellationToken cancellationToken)
    {
        var article = await db.Articles.VisibleTo(viewer).SingleOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException();
        viewer.DemandWritingFor(article.DepartmentId);
        VersionCheck.Ensure(article.Version, version);
        return article;
    }

    /// <summary>
    /// Where an article goes is checked like where it comes from. Otherwise somebody could put words into the
    /// mouth of another department. What it already has may stay, also when it is no longer active.
    /// </summary>
    private async Task CheckPlacementAsync(
        TicketViewer viewer, ArticleRequest request, Article? current, CancellationToken cancellationToken)
    {
        var (departmentId, categoryId) = (request.DepartmentId, request.CategoryId);
        var staysInDepartment = current is not null && current.DepartmentId == departmentId;

        if (departmentId is not null && !staysInDepartment && !await db.Departments.AnyAsync(
            d => d.Id == departmentId && d.OrganizationId == viewer.OrganizationId && d.IsActive, cancellationToken))
        {
            throw new RequestValidationException("departmentId", "Choose a department from the list.");
        }

        viewer.DemandWritingFor(departmentId);

        if (categoryId is not null
            && !(staysInDepartment && current!.CategoryId == categoryId)
            && !await db.TicketCategories.AnyAsync(
                c => c.Id == categoryId && c.DepartmentId == departmentId && c.IsActive, cancellationToken))
        {
            throw new RequestValidationException("categoryId", "Choose a category of this department.");
        }
    }

    private async Task<ArticleDetail> ReadAsync(TicketViewer viewer, Guid id, CancellationToken cancellationToken)
    {
        var found = await db.Articles
            .AsNoTracking()
            .VisibleTo(viewer)
            .Where(a => a.Id == id)
            .Select(a => new
            {
                Article = a,
                Department = db.Departments.Where(d => d.Id == a.DepartmentId).Select(d => d.Name).SingleOrDefault(),
                Category = db.TicketCategories.Where(c => c.Id == a.CategoryId).Select(c => c.Name).SingleOrDefault(),
                Author = db.Users.Where(u => u.Id == a.AuthorId).Select(u => new PersonReference(u.Id, u.DisplayName)).Single(),
            })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
        var article = found.Article;

        return new ArticleDetail(
            article.Id, article.Title, article.Body, Reference(article.DepartmentId, found.Department),
            Reference(article.CategoryId, found.Category), article.State, found.Author, article.CreatedAt, article.PublishedAt,
            article.UpdatedAt, article.Version, viewer.MayWriteFor(article.DepartmentId));
    }

    private static NamedReference? Reference(Guid? id, string? name) =>
        id is { } known && name is not null ? new NamedReference(known, name) : null;

    private static ArticleContent ToContent(ArticleRequest request) =>
        new(request.Title, request.Body, request.DepartmentId, request.CategoryId, request.State!.Value);

    /// <summary>The log notes that the text was rewritten. The text itself can fill pages, so it is not copied.</summary>
    private void Audit(
        TicketViewer viewer, string action, Article article, AuditFields? before, AuditFields? after, bool isRewritten = false)
    {
        var changes = AuditFields.Compare(before, after);

        if (isRewritten)
        {
            changes.Add(new AuditChange("body", null, null));
        }

        audit.Record(
            viewer.OrganizationId, viewer.UserId, action, new AuditSubject(AuditEntities.Article, article.Id, article.Title), changes);
    }

    private async Task<AuditFields> DescribeAsync(Article article, CancellationToken cancellationToken) => new AuditFields()
        .Add("title", article.Title)
        .Add("department", await db.Departments
            .Where(d => d.Id == article.DepartmentId).Select(d => d.Name).SingleOrDefaultAsync(cancellationToken))
        .Add("category", await db.TicketCategories
            .Where(c => c.Id == article.CategoryId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken))
        .Add("state", article.State.ToString());
}
