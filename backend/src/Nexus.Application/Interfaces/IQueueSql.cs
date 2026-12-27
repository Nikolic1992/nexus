using Nexus.Domain.Entities;

namespace Nexus.Application.Interfaces;

/// <summary>Claims on queued work. They last until the transaction ends.</summary>
public interface IQueueSql
{
    /// <summary>Claims the work that has been due for longest and that no other instance holds.</summary>
    Task<TWork?> ClaimAsync<TWork>(DateTimeOffset now, CancellationToken cancellationToken)
        where TWork : QueuedWork;

    /// <summary>Waits for one piece of work and locks it. Null when it no longer exists or is done.</summary>
    Task<TWork?> LockAsync<TWork>(Guid id, CancellationToken cancellationToken)
        where TWork : QueuedWork;

    /// <summary>What was put aside after the last attempt, in all queues.</summary>
    IQueryable<FailedWorkRow> Failed();
}

/// <param name="Queue">The name of the entity.</param>
/// <param name="Type">What had happened, such as "ticket.created".</param>
/// <param name="TicketId">Null when the message does not name one.</param>
public sealed record FailedWorkRow(
    Guid Id, string Queue, string Type, Guid? TicketId, string? LastError, DateTimeOffset OccurredAt, DateTimeOffset FailedAt);
