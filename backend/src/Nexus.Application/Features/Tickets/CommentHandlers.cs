using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>Newest first, so that the first page holds what was said last.</summary>
public sealed record ActivityQuery : IPagedQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 50;
}

internal sealed class ActivityQueryValidator : AbstractValidator<ActivityQuery>
{
    public ActivityQueryValidator() => this.Paged();
}

/// <param name="Search">A part of the name or email address. The first ten by name when omitted.</param>
public sealed record ColleagueSearch(string? Search = null);

internal sealed class ColleagueSearchValidator : AbstractValidator<ColleagueSearch>
{
    public ColleagueSearchValidator() => RuleFor(r => r.Search).PersonSearch();
}

public sealed class ListCommentsHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    public async Task<PagedResult<TicketCommentItem>> HandleAsync(
        Guid userId, Guid ticketId, ActivityQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        await db.FindTargetAsync(viewer, ticketId, cancellationToken);

        var comments = db.TicketComments.VisibleTo(db.Tickets, viewer).Where(c => c.TicketId == ticketId);
        var items = await (
            from comment in comments
            join author in db.Users on comment.AuthorId equals author.Id
            orderby comment.CreatedAt descending, comment.Id descending
            select new TicketCommentItem(
                comment.Id,
                new PersonReference(author.Id, author.DisplayName),
                comment.Body,
                comment.IsInternal,
                comment.CreatedAt))
            .TakePage(query)
            .ToListAsync(cancellationToken);

        return new PagedResult<TicketCommentItem>(
            items, query.Page, query.PageSize, await comments.CountAsync(cancellationToken));
    }
}

public sealed class AddCommentHandler(
    IApplicationDbContext db,
    IIdempotentExecutor idempotency,
    TicketViewerReader viewers,
    SlaTracker sla,
    TimeProvider timeProvider)
{
    public async Task<TicketCommentItem> HandleAsync(
        Guid userId, Guid ticketId, AddCommentRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var target = await db.FindTargetAsync(viewer, ticketId, cancellationToken);

        // Refused, never published as an ordinary reply: the writer meant it for colleagues only.
        if (request.IsInternal && !viewer.WorksIn(target.DepartmentId))
        {
            throw new AccessDeniedException("Only the department that handles this ticket can write internal notes.");
        }

        return await idempotency.ExecuteAsync(
            new IdempotentRequest(userId, idempotencyKey, $"tickets.comment:{ticketId}", request),
            async ct =>
            {
                var now = timeProvider.GetUtcNow();

                if (!request.IsInternal)
                {
                    await sla.AnswerAsync(ticketId, userId, now, ct);
                }

                await db.TouchAsync(ticketId, request.IsInternal, now, ct);

                var comment = TicketComment.Create(ticketId, userId, request.Body, request.IsInternal, now);
                db.TicketComments.Add(comment);
                var entry = TicketHistoryEntry.Create(
                    ticketId, userId, TicketAction.CommentAdded, now, isInternal: request.IsInternal);
                db.TicketHistory.Add(entry);
                db.TicketMentions.AddRange(
                    (await ResolveMentionsAsync(viewer, target, request, ct)).Select(id => TicketMention.Create(entry, id)));
                await db.SaveChangesAsync(ct);

                var author = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).SingleAsync(ct);
                return new TicketCommentItem(
                    comment.Id, new PersonReference(userId, author), comment.Body, comment.IsInternal, comment.CreatedAt);
            },
            cancellationToken);
    }

    /// <summary>
    /// Refuses a name that the note would not reach. Leaving it out silently would let the writer believe that
    /// the colleague had been told.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> ResolveMentionsAsync(
        TicketViewer viewer, TicketTarget target, AddCommentRequest request, CancellationToken cancellationToken)
    {
        if (request.Mentions is not { Count: > 0 } mentions)
        {
            return [];
        }

        var ids = mentions.Distinct().ToArray();
        var reached = await db.StaffOf(viewer.OrganizationId, target.DepartmentId)
            .CountAsync(u => ids.Contains(u.Id), cancellationToken);

        return reached == ids.Length
            ? ids
            : throw new RequestValidationException("mentions", "Somebody you mention cannot read internal notes on this ticket.");
    }
}

/// <summary>The people who can read internal notes of a ticket, for naming them in one.</summary>
public sealed class SearchColleaguesHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    private const int MaxResults = 10;

    public async Task<IReadOnlyList<PersonReference>> HandleAsync(
        Guid userId, Guid ticketId, ColleagueSearch request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var target = await db.FindTargetAsync(viewer, ticketId, cancellationToken);

        if (!viewer.WorksIn(target.DepartmentId))
        {
            throw new AccessDeniedException("Only the department that handles this ticket can write internal notes.");
        }

        return await db.StaffOf(viewer.OrganizationId, target.DepartmentId)
            .Where(u => u.Id != userId)
            .Matching(request.Search)
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
            .Take(MaxResults)
            .Select(u => new PersonReference(u.Id, u.DisplayName))
            .ToListAsync(cancellationToken);
    }
}

public sealed class ListHistoryHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    public async Task<PagedResult<TicketHistoryItem>> HandleAsync(
        Guid userId, Guid ticketId, ActivityQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        await db.FindTargetAsync(viewer, ticketId, cancellationToken);

        var history = db.TicketHistory.AsNoTracking().VisibleTo(db.Tickets, viewer).Where(h => h.TicketId == ticketId);
        var items = await (
            from entry in history
            from actor in db.Users.Where(u => u.Id == entry.ActorId).DefaultIfEmpty()
            orderby entry.OccurredAt descending, entry.Id descending
            select new TicketHistoryItem(
                entry.Id,
                actor == null ? null : new PersonReference(actor.Id, actor.DisplayName),
                entry.Action,
                entry.IsInternal,
                entry.Changes,
                entry.OccurredAt))
            .TakePage(query)
            .ToListAsync(cancellationToken);

        var hidden = await db.FindHiddenLinksAsync(viewer, items.SelectMany(i => i.Changes), cancellationToken);

        return new PagedResult<TicketHistoryItem>(
            [.. items.Select(i => i with { Changes = [.. i.Changes.Where(c => !hidden.Contains(c))] })],
            query.Page, query.PageSize, await history.CountAsync(cancellationToken));
    }
}
