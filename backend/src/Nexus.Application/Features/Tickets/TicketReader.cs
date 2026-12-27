using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>Builds the ticket workspace's data. Commands return the same shape after a change.</summary>
public sealed class TicketReader(IApplicationDbContext db, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<TicketDetail> GetAsync(Guid userId, Guid ticketId, CancellationToken cancellationToken) =>
        await FindAsync(await viewers.GetAsync(userId, cancellationToken), ticketId, cancellationToken)
        ?? throw new NotFoundException();

    /// <summary>Returns null when the viewer cannot see the ticket.</summary>
    public async Task<TicketDetail?> FindAsync(TicketViewer viewer, Guid ticketId, CancellationToken cancellationToken)
    {
        var row = await (
            from ticket in db.Tickets.AsNoTracking().VisibleTo(viewer)
            where ticket.Id == ticketId
            join department in db.Departments on ticket.DepartmentId equals department.Id
            join requester in db.Users on ticket.RequesterId equals requester.Id
            from team in db.Teams.Where(t => t.Id == ticket.TeamId).DefaultIfEmpty()
            from category in db.TicketCategories.Where(c => c.Id == ticket.CategoryId).DefaultIfEmpty()
            from assignee in db.Users.Where(u => u.Id == ticket.AssigneeId).DefaultIfEmpty()
            select new
            {
                Ticket = ticket,
                Department = new NamedReference(department.Id, department.Name),
                Team = team == null ? null : new NamedReference(team.Id, team.Name),
                Category = category == null ? null : new NamedReference(category.Id, category.Name),
                Requester = new RequesterReference(requester.Id, requester.DisplayName, requester.Email!),
                Assignee = assignee == null ? null : new PersonReference(assignee.Id, assignee.DisplayName),
                Tags = ticket.Tags.Select(tag => tag.Name).OrderBy(name => name).ToList(),
                IsWatching = db.TicketWatchers.Any(w => w.TicketId == ticket.Id && w.UserId == viewer.UserId),
            }).SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var t = row.Ticket;
        var isClosed = t.Status == TicketStatus.Closed;

        return new TicketDetail(
            t.Id,
            TicketNumber.Format(t.Number),
            t.Subject,
            t.Description,
            t.Status,
            t.Priority,
            row.Department,
            row.Team,
            row.Category,
            row.Requester,
            row.Assignee,
            t.DueAt,
            t.ResolvedAt,
            t.ClosedAt,
            t.CreatedAt,
            t.UpdatedAt,
            t.Version,
            row.Tags,
            await RelatedAsync(viewer, ticketId, cancellationToken),
            await AttachmentsAsync(viewer, ticketId, cancellationToken),
            viewer.WorksIn(t.DepartmentId) ? await SlaAsync(ticketId, cancellationToken) : null,
            row.IsWatching,
            [.. TicketStatusTransitions.From(t.Status).Where(status => viewer.MayMoveTo(status, t.DepartmentId))],
            new TicketAbilities(
                Edit: !isClosed && viewer.May(Permissions.TicketsUpdate, t.DepartmentId),
                Assign: !isClosed && viewer.May(Permissions.TicketsAssign, t.DepartmentId),
                Reply: !isClosed,
                WriteNotes: !isClosed && viewer.WorksIn(t.DepartmentId),
                Delete: viewer.May(Permissions.TicketsDelete, t.DepartmentId)));
    }

    /// <summary>A related ticket that the viewer may not open is not mentioned either.</summary>
    private async Task<List<RelatedTicketItem>> RelatedAsync(
        TicketViewer viewer, Guid ticketId, CancellationToken cancellationToken)
    {
        // The identifiers first. As one condition with an "or", this would go through all tickets.
        var ids = db.RelatedTickets.Where(r => r.TicketId == ticketId).Select(r => r.RelatedTicketId)
            .Concat(db.RelatedTickets.Where(r => r.RelatedTicketId == ticketId).Select(r => r.TicketId));
        var related = await db.Tickets.VisibleTo(viewer)
            .Where(t => ids.Contains(t.Id))
            .OrderBy(t => t.Number)
            .Select(t => new { t.Id, t.Number, t.Subject, t.Status })
            .ToListAsync(cancellationToken);

        return [.. related.Select(t => new RelatedTicketItem(t.Id, TicketNumber.Format(t.Number), t.Subject, t.Status))];
    }

    private async Task<List<SlaTargetItem>> SlaAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var targets = await db.SlaTracking.AsNoTracking().Where(s => s.TicketId == ticketId).ToListAsync(cancellationToken);
        return [.. targets.OrderBy(s => s.Kind).Select(s => SlaStates.ToItem(s, now))];
    }

    private Task<List<TicketAttachmentItem>> AttachmentsAsync(
        TicketViewer viewer, Guid ticketId, CancellationToken cancellationToken) =>
        db.TicketAttachments
            .VisibleTo(db.Tickets, viewer)
            .Where(a => a.TicketId == ticketId)
            .ToItems(db)
            .ToListAsync(cancellationToken);
}

internal static class AttachmentProjection
{
    /// <summary>Oldest first.</summary>
    public static IQueryable<TicketAttachmentItem> ToItems(
        this IQueryable<TicketAttachment> attachments, IApplicationDbContext db) =>
        from attachment in attachments
        join uploader in db.Users on attachment.UploadedById equals uploader.Id
        orderby attachment.CreatedAt, attachment.Id
        select new TicketAttachmentItem(
            attachment.Id,
            attachment.CommentId,
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.IsInternal,
            new PersonReference(uploader.Id, uploader.DisplayName),
            attachment.CreatedAt);
}
