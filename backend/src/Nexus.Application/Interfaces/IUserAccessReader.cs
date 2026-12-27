namespace Nexus.Application.Interfaces;

/// <summary>
/// What an active user may do right now. <see cref="Stamp"/> is derived from Identity's security stamp,
/// so it changes with the password and invalidates access tokens issued before.
/// </summary>
public sealed record UserAccess(string Stamp, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);

public interface IUserAccessReader
{
    /// <summary>Returns null when the user does not exist or is deactivated. At most a minute old.</summary>
    Task<UserAccess?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Skips the cached copy and replaces it.</summary>
    Task<UserAccess?> GetFreshAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// For many people at once, after a change is saved. Each is read again with their next request. If Redis
    /// cannot be reached at that moment, the old state applies for a minute at most.
    /// </summary>
    Task ForgetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
