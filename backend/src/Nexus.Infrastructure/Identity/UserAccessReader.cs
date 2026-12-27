using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.Application.Interfaces;
using Nexus.Infrastructure.Persistence;

namespace Nexus.Infrastructure.Identity;

/// <summary>
/// Read on every authenticated request, so it is cached. Only Redis holds it: a copy in each instance's
/// memory could not be withdrawn from the others when a role changes.
/// </summary>
internal sealed partial class UserAccessReader(
    HybridCache cache, IServiceScopeFactory scopeFactory, ILogger<UserAccessReader> logger) : IUserAccessReader
{
    private static readonly HybridCacheEntryOptions CacheOptions = new()
    {
        Expiration = TimeSpan.FromSeconds(60),
        Flags = HybridCacheEntryFlags.DisableLocalCache,
    };

    public async Task<UserAccess?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(
            Key(userId), ct => new ValueTask<UserAccess?>(LoadAsync(userId, ct)), CacheOptions, cancellationToken: cancellationToken);

    public async Task<UserAccess?> GetFreshAsync(Guid userId, CancellationToken cancellationToken)
    {
        var access = await LoadAsync(userId, cancellationToken);
        await cache.SetAsync(Key(userId), access, CacheOptions, cancellationToken: cancellationToken);
        return access;
    }

    public async Task ForgetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        try
        {
            await cache.RemoveAsync(userIds.Select(Key), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The change is saved by now, so it must not look as if it had failed.
            LogNotForgotten(logger, exception, userIds.Count);
        }
    }

    private static string Key(Guid userId) => $"perm:{userId}";

    /// <summary>
    /// Uses a scope of its own. Concurrent requests for one user share a single load, and it must survive
    /// if the request that happened to start it is cancelled and its DbContext disposed.
    /// </summary>
    private async Task<UserAccess?> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NexusDbContext>();

        var user = await db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new
            {
                u.SecurityStamp,
                Roles = db.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!)
                    .OrderBy(name => name)
                    .ToList(),
                Permissions = db.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(db.RolePermissions, ur => ur.RoleId, rp => rp.RoleId, (_, rp) => rp.Permission)
                    .Distinct()
                    .OrderBy(permission => permission)
                    .ToList(),
            })
            .AsSplitQuery()
            .SingleOrDefaultAsync(cancellationToken);

        return user is null ? null : new UserAccess(HashStamp(user.SecurityStamp), user.Roles, user.Permissions);
    }

    /// <summary>Identity treats the stamp as a secret, and tokens can be read by their holder.</summary>
    private static string HashStamp(string? securityStamp) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp ?? "")).AsSpan(0, 16));

    [LoggerMessage(LogLevel.Warning, "The cached access of {Count} people could not be withdrawn. It may be out of date for a minute")]
    private static partial void LogNotForgotten(ILogger logger, Exception exception, int count);
}
