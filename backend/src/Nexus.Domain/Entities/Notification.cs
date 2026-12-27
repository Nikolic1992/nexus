using Nexus.Domain.Common;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities;

/// <summary>
/// That somebody was told about an event on a ticket. Holds no text of its own: subject, names and values are
/// read from the ticket when the notification is shown, through the same filter as the ticket itself. Whoever
/// can no longer see the ticket therefore no longer sees the notification either.
/// </summary>
public sealed class Notification : Entity, ITicketContent
{
    private Notification() { }

    public Guid UserId { get; private set; }

    /// <summary>The entry of the ticket's history. Together with the person it is unique, so nobody is told twice.</summary>
    public Guid EventId { get; private set; }

    public Guid TicketId { get; private set; }

    public NotificationKind Kind { get; private set; }

    public bool IsInternal { get; private set; }

    /// <summary>When it arrived, which is a few seconds after the event.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    public static Notification Create(Guid userId, TicketHistoryEntry cause, NotificationKind kind, DateTimeOffset now) => new()
    {
        UserId = userId,
        EventId = cause.Id,
        TicketId = cause.TicketId,
        Kind = kind,
        IsInternal = cause.IsInternal,
        CreatedAt = now,
    };
}

/// <summary>A wish that differs from the default, which is to be told everything.</summary>
public sealed class NotificationPreference
{
    private NotificationPreference() { }

    public Guid UserId { get; private set; }

    public NotificationKind Kind { get; private set; }

    public NotificationChannel Channel { get; private set; }

    public bool IsEnabled { get; private set; }

    public static NotificationPreference Create(Guid userId, NotificationKind kind, NotificationChannel channel, bool isEnabled) =>
        new() { UserId = userId, Kind = kind, Channel = channel, IsEnabled = isEnabled };
}
