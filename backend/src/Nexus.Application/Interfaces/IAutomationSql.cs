using Nexus.Application.Common;
using Nexus.Domain.Entities;

namespace Nexus.Application.Interfaces;

/// <summary>
/// The locks behind SLA tracking and automation. All of them end with the transaction. When an instance
/// dies, PostgreSQL rolls its transaction back, and what it had claimed is free again (ADR 0009).
/// </summary>
/// <remarks>
/// Always taken in the order rules, tracking, ticket. Transactions that kept to different orders could wait
/// for each other.
/// </remarks>
public interface IAutomationSql
{
    /// <summary>
    /// Keeps policies and hours as they are while a ticket is measured by them. Tickets share the lock.
    /// Whoever changes a policy or the hours takes it alone, and can then bring all open tickets in line
    /// without missing one that is being created at that moment.
    /// </summary>
    /// <exception cref="BusyException">The wait was too long.</exception>
    Task LockRulesAsync(bool exclusive, CancellationToken cancellationToken);

    /// <summary>Loads a ticket's targets as they are now and keeps others from changing them.</summary>
    Task<List<SlaTracking>> LockTrackingAsync(Guid ticketId, CancellationToken cancellationToken);

    /// <summary>
    /// Claims targets whose deadline has passed or come close without having been marked. Skips those that
    /// another instance holds.
    /// </summary>
    Task<List<SlaTracking>> ClaimDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Adds or replaces any number of targets. Only for the holder of the exclusive lock on the rules, who has
    /// read them after taking it.
    /// </summary>
    Task SaveTrackingAsync(IReadOnlyCollection<SlaTracking> targets, CancellationToken cancellationToken);

    /// <summary>Under the same condition.</summary>
    Task DeleteTrackingAsync(IReadOnlyCollection<SlaTracking> targets, CancellationToken cancellationToken);
}
