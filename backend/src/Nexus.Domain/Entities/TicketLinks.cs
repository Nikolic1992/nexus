using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Entities;

public sealed class TicketWatcher
{
    private TicketWatcher() { }

    public Guid TicketId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static TicketWatcher Create(Guid ticketId, Guid userId, DateTimeOffset now) =>
        new() { TicketId = ticketId, UserId = userId, CreatedAt = now };
}

/// <summary>
/// A colleague named in an internal note. Kept apart from the text, where a name is only a name: two people
/// can have the same one, and it can change.
/// </summary>
public sealed class TicketMention
{
    private TicketMention() { }

    /// <summary>The entry in the history that announces the note.</summary>
    public Guid EventId { get; private set; }

    public Guid UserId { get; private set; }

    public static TicketMention Create(TicketHistoryEntry note, Guid userId) => new() { EventId = note.Id, UserId = userId };
}

/// <summary>
/// A link without a direction. The smaller identifier always comes first, so a pair has exactly one row
/// however it was entered.
/// </summary>
public sealed class RelatedTicket
{
    private RelatedTicket() { }

    public Guid TicketId { get; private set; }

    public Guid RelatedTicketId { get; private set; }

    public static RelatedTicket Create(Guid first, Guid second)
    {
        if (first == second)
        {
            throw new DomainException("ticket.related_to_itself", "A ticket cannot be related to itself.");
        }

        var (lower, higher) = InOrder(first, second);
        return new RelatedTicket { TicketId = lower, RelatedTicketId = higher };
    }

    /// <summary>Compares the text form, which is how PostgreSQL orders identifiers. Guid.CompareTo may differ.</summary>
    public static (Guid Lower, Guid Higher) InOrder(Guid first, Guid second) =>
        string.CompareOrdinal(first.ToString(), second.ToString()) < 0 ? (first, second) : (second, first);
}
