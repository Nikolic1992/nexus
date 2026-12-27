using Nexus.Application.Common;

namespace Nexus.Application.Interfaces;

/// <summary>
/// The locks behind changes to people, roles, departments and teams. All of them end with the transaction.
/// </summary>
/// <remarks>
/// Always taken in the order administration, department, team, person, ticket. Whoever has one of the rows
/// for themselves never waits for the lock on the SLA rules (ADR 0011).
/// </remarks>
public interface IAdministrationSql
{
    /// <summary>
    /// One administrative change after the other. What somebody may do, and who else is still there to do it,
    /// is read after taking it, so two administrators cannot remove each other.
    /// </summary>
    /// <exception cref="BusyException">The wait was too long.</exception>
    Task LockAdministrationAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a department, a team and a person from being deactivated while a ticket is given to them. Any
    /// number of tickets can hold it at once.
    /// </summary>
    Task HoldPlacementAsync(Guid departmentId, Guid? teamId, Guid? assigneeId, CancellationToken cancellationToken);

    /// <summary>Waits for those who hold the department, and keeps others from holding it.</summary>
    Task LockDepartmentAsync(Guid departmentId, CancellationToken cancellationToken);

    Task LockTeamAsync(Guid teamId, CancellationToken cancellationToken);

    Task LockUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    Task LockTicketsAsync(IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken);

    /// <summary>How many saved views of the organisation's people filter by this value.</summary>
    Task<int> CountSavedViewsAsync(Guid organizationId, SavedViewField field, Guid value, CancellationToken cancellationToken);
}

/// <summary>The filters of a saved view that name something an administrator can deactivate.</summary>
public enum SavedViewField
{
    DepartmentId,
    TeamId,
    CategoryId,
    Assignee,
}
