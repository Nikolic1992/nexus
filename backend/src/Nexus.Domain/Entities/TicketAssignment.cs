using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>A period during which one agent owned a ticket. Performance reports are built from these.</summary>
public sealed class TicketAssignment : Entity
{
    private TicketAssignment() { }

    public Guid TicketId { get; private set; }

    public Guid AssigneeId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    internal static TicketAssignment Start(Guid ticketId, Guid assigneeId, DateTimeOffset now) =>
        new() { TicketId = ticketId, AssigneeId = assigneeId, StartedAt = now };

    internal void End(DateTimeOffset now) => EndedAt ??= now;
}
