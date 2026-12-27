using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>What has to be known about a ticket before something is added to it.</summary>
internal sealed record TicketTarget(Guid Id, Guid DepartmentId);

internal static class TicketActivity
{
    /// <summary>The change in the history of a ticket that holds the number of another one.</summary>
    public const string RelatedTicketField = "relatedTicket";

    public static async Task<TicketTarget> FindTargetAsync(
        this IApplicationDbContext db, TicketViewer viewer, Guid ticketId, CancellationToken cancellationToken) =>
        await db.Tickets
            .VisibleTo(viewer)
            .Where(t => t.Id == ticketId)
            .Select(t => new TicketTarget(t.Id, t.DepartmentId))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();

    /// <summary>
    /// Locks the ticket until the transaction ends and refuses when it is closed, so that a reply cannot
    /// slip in behind a colleague who is closing it. Leaves the version alone (ADR 0005), and moves the
    /// time of the last update only for public activity, because requesters can see it.
    /// </summary>
    public static async Task TouchAsync(
        this IApplicationDbContext db, Guid ticketId, bool isInternal, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var updated = await db.Tickets
            .Where(t => t.Id == ticketId && t.DeletedAt == null && t.Status != TicketStatus.Closed)
            .ExecuteUpdateAsync(
                update => update.SetProperty(t => t.UpdatedAt, t => isInternal ? t.UpdatedAt : now), cancellationToken);

        if (updated == 0)
        {
            throw Ticket.Closed();
        }
    }

    /// <summary>
    /// Finds which of these changes name a ticket that the viewer cannot see. A number alone says that the
    /// ticket exists, and with whose work it has to do.
    /// </summary>
    public static async Task<IReadOnlySet<TicketChange>> FindHiddenLinksAsync(
        this IApplicationDbContext db, TicketViewer viewer, IEnumerable<TicketChange> changes, CancellationToken cancellationToken)
    {
        var links = changes.Where(c => c.Field == RelatedTicketField).ToHashSet();
        if (links.Count == 0)
        {
            return links;
        }

        var numbers = links.Select(NumberIn).Distinct().ToList();
        var visible = await db.Tickets
            .VisibleTo(viewer)
            .Where(t => numbers.Contains(t.Number))
            .Select(t => t.Number)
            .ToListAsync(cancellationToken);

        links.RemoveWhere(link => visible.Contains(NumberIn(link)));
        return links;

        static long NumberIn(TicketChange link) =>
            TicketNumber.TryParse(link.To ?? link.From ?? "", out var number) ? number : 0;
    }
}
