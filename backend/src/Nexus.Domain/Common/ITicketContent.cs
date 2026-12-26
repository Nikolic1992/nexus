namespace Nexus.Domain.Common;

/// <summary>
/// Something that belongs to a ticket and may be meant for staff only. Every query over it goes through
/// one filter, which hides internal rows from people who may not read them.
/// </summary>
public interface ITicketContent
{
    Guid TicketId { get; }

    bool IsInternal { get; }
}
