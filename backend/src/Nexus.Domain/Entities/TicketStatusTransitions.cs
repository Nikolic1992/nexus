using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities;

/// <summary>The lifecycle from docs/product-requirements.md. Clients receive it from the API, never copy it.</summary>
public static class TicketStatusTransitions
{
    private static readonly Dictionary<TicketStatus, TicketStatus[]> Allowed = new()
    {
        [TicketStatus.New] = [TicketStatus.Open, TicketStatus.InProgress, TicketStatus.Resolved],
        [TicketStatus.Open] =
            [TicketStatus.InProgress, TicketStatus.PendingCustomer, TicketStatus.PendingInternal, TicketStatus.Resolved],
        [TicketStatus.InProgress] =
            [TicketStatus.Open, TicketStatus.PendingCustomer, TicketStatus.PendingInternal, TicketStatus.Resolved],
        [TicketStatus.PendingCustomer] = [TicketStatus.InProgress, TicketStatus.Resolved],
        [TicketStatus.PendingInternal] = [TicketStatus.InProgress, TicketStatus.Resolved],
        [TicketStatus.Resolved] = [TicketStatus.Closed, TicketStatus.Reopened],
        [TicketStatus.Closed] = [TicketStatus.Reopened],
        [TicketStatus.Reopened] =
            [TicketStatus.InProgress, TicketStatus.PendingCustomer, TicketStatus.PendingInternal, TicketStatus.Resolved],
    };

    public static IReadOnlyList<TicketStatus> From(TicketStatus status) => Allowed[status];
}
