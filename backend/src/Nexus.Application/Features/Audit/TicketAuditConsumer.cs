using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Messaging;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Audit;

/// <summary>
/// Copies what happened to tickets into the audit log. The history of the ticket is written with the change
/// itself and remains the original; this makes all of it readable in one place, without every save having to
/// wait for a second record.
/// </summary>
public sealed class TicketAuditConsumer(IApplicationDbContext db) : IOutboxConsumer
{
    public bool WantsToHear(string type) => TicketEvent.IsTypeOf(type);

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var historyId = TicketEvent.Read(message).HistoryId;

        // The entry has the identifier of its original, so a repeated message finds it and adds nothing.
        if (await db.AuditLog.AnyAsync(a => a.Id == historyId, cancellationToken))
        {
            return;
        }

        // Deleted tickets as well: that somebody deleted one is what an audit is for.
        var source = await (
            from entry in db.TicketHistory.AsNoTracking()
            join ticket in db.Tickets on entry.TicketId equals ticket.Id
            where entry.Id == historyId
            select new { Entry = entry, ticket.OrganizationId, ticket.Number })
            .SingleAsync(cancellationToken);

        db.AuditLog.Add(AuditEntry.Create(
            source.OrganizationId,
            source.Entry.ActorId,
            message.Type,
            new AuditSubject(AuditEntities.Ticket, source.Entry.TicketId, TicketNumber.Format(source.Number)),
            [.. source.Entry.Changes.Select(Shorten)],
            source.Entry.OccurredAt,
            sourceId: historyId));
    }

    /// <summary>
    /// Descriptions can fill pages and say anything. The log notes that one was changed; the ticket has the
    /// text, for those who may read it.
    /// </summary>
    private static AuditChange Shorten(TicketChange change) =>
        change.Field == "description" ? new(change.Field, null, null) : new(change.Field, change.From, change.To);
}
