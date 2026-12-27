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

internal sealed class ActivityQueryValidator : FluentValidation.AbstractValidator<ActivityQuery>
{
    public ActivityQueryValidator() => this.Paged();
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
                db.TicketHistory.Add(TicketHistoryEntry.Create(
                    ticketId, userId, TicketAction.CommentAdded, now, isInternal: request.IsInternal));
                await db.SaveChangesAsync(ct);

                var author = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).SingleAsync(ct);
                return new TicketCommentItem(
                    comment.Id, new PersonReference(userId, author), comment.Body, comment.IsInternal, comment.CreatedAt);
            },
            cancellationToken);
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

        return new PagedResult<TicketHistoryItem>(
            items, query.Page, query.PageSize, await history.CountAsync(cancellationToken));
    }
}
