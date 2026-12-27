using Nexus.Domain.Common;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities;

/// <summary>
/// One field before and after. People, teams and categories are written as the names they had at the time,
/// because the record must not change when somebody is renamed later.
/// </summary>
public sealed record TicketChange(string Field, string? From, string? To);

/// <summary>
/// The business audit trail of a ticket. Rows are only ever added, in the same transaction as the change
/// they describe. Each one also produces an outbox message (ADR 0006).
/// </summary>
public sealed class TicketHistoryEntry : Entity, ITicketContent
{
    private TicketHistoryEntry() { }

    public Guid TicketId { get; private set; }

    /// <summary>The person who did it. Nobody for what NEXUS does by itself (ADR 0009).</summary>
    public Guid? ActorId { get; private set; }

    public TicketAction Action { get; private set; }

    /// <summary>Hidden from people who may not read internal notes, because it would reveal that one exists.</summary>
    public bool IsInternal { get; private set; }

    public IReadOnlyList<TicketChange> Changes { get; private set; } = [];

    public DateTimeOffset OccurredAt { get; private set; }

    public static TicketHistoryEntry Create(
        Guid ticketId,
        Guid? actorId,
        TicketAction action,
        DateTimeOffset now,
        IReadOnlyList<TicketChange>? changes = null,
        bool isInternal = false) => new()
        {
            TicketId = ticketId,
            ActorId = actorId,
            Action = action,
            IsInternal = isInternal,
            Changes = changes ?? [],
            OccurredAt = now,
        };
}
