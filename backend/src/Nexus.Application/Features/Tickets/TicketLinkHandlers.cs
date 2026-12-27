using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>Both directions succeed when there is nothing to do, so a repeated click is harmless.</summary>
public sealed class WatchTicketHandler(IApplicationDbContext db, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task WatchAsync(Guid userId, Guid ticketId, CancellationToken cancellationToken)
    {
        await FindAsync(userId, ticketId, cancellationToken);

        if (await Mine(userId, ticketId).AnyAsync(cancellationToken))
        {
            return;
        }

        db.TicketWatchers.Add(TicketWatcher.Create(ticketId, userId, timeProvider.GetUtcNow()));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A second click can arrive before the first one is saved. The primary key keeps one row.
            if (!await Mine(userId, ticketId).AnyAsync(cancellationToken))
            {
                throw;
            }
        }
    }

    public async Task UnwatchAsync(Guid userId, Guid ticketId, CancellationToken cancellationToken)
    {
        await FindAsync(userId, ticketId, cancellationToken);
        await Mine(userId, ticketId).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task FindAsync(Guid userId, Guid ticketId, CancellationToken cancellationToken) =>
        await db.FindTargetAsync(await viewers.GetAsync(userId, cancellationToken), ticketId, cancellationToken);

    private IQueryable<TicketWatcher> Mine(Guid userId, Guid ticketId) =>
        db.TicketWatchers.Where(w => w.TicketId == ticketId && w.UserId == userId);
}

/// <summary>
/// Links tickets without a direction. The history entries are internal: they name a ticket that the
/// requester of the other one may not be allowed to know about.
/// </summary>
public sealed class RelatedTicketHandler(
    IApplicationDbContext db, TicketViewerReader viewers, TicketReader reader, TimeProvider timeProvider)
{
    public async Task<TicketDetail> AddAsync(
        Guid userId, Guid ticketId, AddRelatedTicketRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        if (!TicketNumber.TryParse(request.Number, out var number))
        {
            throw new ArgumentException("The ticket number was not validated.", nameof(request));
        }

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var ticket = await LoadAsync(viewer, ticketId, ct);
                var other = await db.Tickets.VisibleTo(viewer).AsNoTracking().SingleOrDefaultAsync(t => t.Number == number, ct)
                    ?? throw new RequestValidationException("number", "There is no ticket with this number that you can see.");

                if (other.Id == ticketId)
                {
                    throw new RequestValidationException("number", "A ticket cannot be related to itself.");
                }

                await LockPairAsync(ticketId, other.Id, ct);

                if (await Link(ticketId, other.Id).AnyAsync(ct))
                {
                    return 0;
                }

                db.RelatedTickets.Add(RelatedTicket.Create(ticketId, other.Id));
                Record(TicketAction.RelatedTicketAdded, userId, ticket, other);
                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);

        return await reader.FindAsync(viewer, ticketId, cancellationToken) ?? throw new NotFoundException();
    }

    public async Task<TicketDetail> RemoveAsync(
        Guid userId, Guid ticketId, Guid relatedTicketId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var ticket = await LoadAsync(viewer, ticketId, ct);
                var other = await db.Tickets.VisibleTo(viewer).AsNoTracking().SingleOrDefaultAsync(t => t.Id == relatedTicketId, ct)
                    ?? throw new NotFoundException();

                // One request deletes the row and records it; a repeat finds nothing left to do.
                if (await Link(ticketId, relatedTicketId).ExecuteDeleteAsync(ct) == 0)
                {
                    return 0;
                }

                Record(TicketAction.RelatedTicketRemoved, userId, ticket, other);
                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);

        return await reader.FindAsync(viewer, ticketId, cancellationToken) ?? throw new NotFoundException();
    }

    private async Task<Ticket> LoadAsync(TicketViewer viewer, Guid ticketId, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets.VisibleTo(viewer).AsNoTracking().SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken)
            ?? throw new NotFoundException();
        viewer.Demand(Permissions.TicketsUpdate, ticket.DepartmentId);
        ticket.EnsureNotClosed();
        return ticket;
    }

    private IQueryable<RelatedTicket> Link(Guid first, Guid second)
    {
        var (lower, higher) = RelatedTicket.InOrder(first, second);
        return db.RelatedTickets.Where(r => r.TicketId == lower && r.RelatedTicketId == higher);
    }

    /// <summary>
    /// Locks one ticket of the pair, the same one from either side, so that two people adding the same link
    /// do it one after the other.
    /// </summary>
    private Task<int> LockPairAsync(Guid first, Guid second, CancellationToken cancellationToken)
    {
        var (lower, _) = RelatedTicket.InOrder(first, second);
        return db.Tickets
            .Where(t => t.Id == lower)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), cancellationToken);
    }

    private void Record(TicketAction action, Guid actorId, Ticket ticket, Ticket other)
    {
        var now = timeProvider.GetUtcNow();
        db.TicketHistory.Add(Entry(ticket, other));
        db.TicketHistory.Add(Entry(other, ticket));

        TicketHistoryEntry Entry(Ticket on, Ticket about)
        {
            var number = TicketNumber.Format(about.Number);
            var change = action == TicketAction.RelatedTicketAdded
                ? new TicketChange(TicketActivity.RelatedTicketField, null, number)
                : new TicketChange(TicketActivity.RelatedTicketField, number, null);
            return TicketHistoryEntry.Create(on.Id, actorId, action, now, [change], isInternal: true);
        }
    }
}
