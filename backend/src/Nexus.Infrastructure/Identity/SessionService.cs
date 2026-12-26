using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Application.Features.Auth;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;

namespace Nexus.Infrastructure.Identity;

/// <summary>
/// Every operation locks the user's row first. That puts parallel refreshes in order, and stops a
/// refresh from slipping a new token past a password change that is revoking all of them.
/// </summary>
internal sealed partial class SessionService(
    NexusDbContext db,
    IUserAccessReader accessReader,
    AccessTokenIssuer accessTokens,
    IOptions<AuthOptions> options,
    TimeProvider timeProvider,
    ILogger<SessionService> logger) : ISessionService
{
    private const int TokenBytes = 32;

    private readonly AuthOptions options = options.Value;

    public async Task<AuthSession?> StartAsync(Guid userId, string? securityStamp, CancellationToken cancellationToken)
    {
        var issued = await db.ExecuteInTransactionAsync<Issued?>(
            async ct =>
            {
                var user = await LockUserAsync(userId, ct);
                var now = timeProvider.GetUtcNow();

                // Checked again under the lock: the password was verified against an earlier read.
                if (user is not { IsActive: true } || user.SecurityStamp != securityStamp || user.LockoutEnd > now)
                {
                    return null;
                }

                // Old rows are needed only to recognise replays, which ends with the session they belong to.
                await db.RefreshTokens.Where(t => t.UserId == userId && t.FamilyExpiresAt <= now).ExecuteDeleteAsync(ct);

                var secret = NewSecret();
                var token = RefreshToken.StartFamily(
                    userId, Hash(secret), now, options.SessionIdleLifetime, options.SessionAbsoluteLifetime);
                db.RefreshTokens.Add(token);
                await db.SaveChangesAsync(ct);
                return new Issued(user, secret, token.ExpiresAt);
            },
            cancellationToken);

        if (issued is not null)
        {
            LogSignedIn(logger, userId);
        }

        return await CompleteAsync(issued, cancellationToken);
    }

    public async Task<AuthSession?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = Hash(refreshToken);

        if (await FindOwnerAsync(hash, cancellationToken) is not { } userId)
        {
            return null;
        }

        var issued = await db.ExecuteInTransactionAsync<Issued?>(
            async ct =>
            {
                var user = await LockUserAsync(userId, ct);
                var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
                var now = timeProvider.GetUtcNow();

                if (user is not { IsActive: true } || token is null)
                {
                    return null;
                }

                if (!token.IsUsable(now))
                {
                    var replacement = token.ReplacedById is { } id
                        ? await db.RefreshTokens.SingleOrDefaultAsync(t => t.Id == id, ct)
                        : null;

                    if (!token.IsLostResponse(replacement, now, options.LostResponseGrace))
                    {
                        await HandleDeadTokenAsync(token, now, ct);
                        return null;
                    }

                    // If a thief received the lost replacement, using it now ends the session.
                    replacement!.Revoke(now);
                }

                var secret = NewSecret();
                var next = token.Rotate(Hash(secret), now, options.SessionIdleLifetime);
                db.RefreshTokens.Add(next);
                await db.SaveChangesAsync(ct);
                return new Issued(user, secret, next.ExpiresAt);
            },
            cancellationToken);

        return await CompleteAsync(issued, cancellationToken);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = Hash(refreshToken);

        if (await FindOwnerAsync(hash, cancellationToken) is not { } userId)
        {
            return;
        }

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                await LockUserAsync(userId, ct);
                var familyId = await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => t.FamilyId).SingleOrDefaultAsync(ct);
                return await RevokeFamilyAsync(familyId, timeProvider.GetUtcNow(), ct);
            },
            cancellationToken);
    }

    public Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = timeProvider.GetUtcNow();
        return db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    /// <summary>A token that merely expired is harmless. One that was used or revoked is a replay.</summary>
    private async Task HandleDeadTokenAsync(RefreshToken token, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (token.UsedAt is null && token.RevokedAt is null)
        {
            return;
        }

        // Zero rows means the session had already ended, for example by signing out.
        if (await RevokeFamilyAsync(token.FamilyId, now, cancellationToken) > 0)
        {
            LogReplay(logger, token.UserId, token.FamilyId);
        }
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset? revokedAt = now;
        return db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.RevokedAt, revokedAt), cancellationToken);
    }

    private Task<Guid?> FindOwnerAsync(byte[] hash, CancellationToken cancellationToken) => db.RefreshTokens
        .Where(t => t.TokenHash == hash)
        .Select(t => (Guid?)t.UserId)
        .SingleOrDefaultAsync(cancellationToken);

    /// <summary>NO KEY: rows that reference the user, such as new tickets, are not blocked.</summary>
    private async Task<ApplicationUser?> LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        // ToList, because composing further would wrap the statement in a subquery.
        var rows = await db.Users
            .FromSql($"SELECT * FROM nexus.users WHERE id = {userId} FOR NO KEY UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return rows.SingleOrDefault();
    }

    /// <summary>Runs after the commit, because the reader uses its own connection.</summary>
    private async Task<AuthSession?> CompleteAsync(Issued? issued, CancellationToken cancellationToken)
    {
        if (issued is null || await accessReader.GetFreshAsync(issued.User.Id, cancellationToken) is not { } access)
        {
            return null;
        }

        var (accessToken, expiresAt) = accessTokens.Issue(issued.User.Id, access.Stamp);
        var user = new CurrentUser(
            issued.User.Id, issued.User.Email!, issued.User.DisplayName, access.Roles, access.Permissions);

        return new AuthSession(accessToken, expiresAt, issued.Secret, issued.ExpiresAt, user);
    }

    private static string NewSecret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>A fast hash is enough: the input is 256 random bits, so it cannot be guessed.</summary>
    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));

    private sealed record Issued(ApplicationUser User, string Secret, DateTimeOffset ExpiresAt);

    [LoggerMessage(LogLevel.Information, "User {UserId} signed in")]
    private static partial void LogSignedIn(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Warning, "Refresh token replayed for user {UserId}; session {FamilyId} was ended")]
    private static partial void LogReplay(ILogger logger, Guid userId, Guid familyId);
}
