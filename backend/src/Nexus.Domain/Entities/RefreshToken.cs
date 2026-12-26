using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>
/// One link in a chain of single-use tokens. Every token issued from the same sign-in shares a
/// <see cref="FamilyId"/>, so a replayed token can end the whole session (ADR 0004).
/// </summary>
public sealed class RefreshToken : Entity
{
    private RefreshToken() { }

    public Guid UserId { get; private set; }

    public Guid FamilyId { get; private set; }

    /// <summary>SHA-256 of the token. The token itself is never stored.</summary>
    public byte[] TokenHash { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The session ends if it is not used before this moment.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The session ends here however often it is used.</summary>
    public DateTimeOffset FamilyExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public Guid? ReplacedById { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static RefreshToken StartFamily(
        Guid userId, byte[] tokenHash, DateTimeOffset now, TimeSpan idleLifetime, TimeSpan absoluteLifetime) =>
        Create(userId, Guid.CreateVersion7(), tokenHash, now, idleLifetime, now + absoluteLifetime);

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && RevokedAt is null && now < ExpiresAt;

    /// <summary>
    /// A browser that reloads while a refresh is running never receives the replacement, and presents
    /// this token again. That is allowed briefly, and only while nobody has used the replacement.
    /// </summary>
    public bool IsLostResponse(RefreshToken? replacement, DateTimeOffset now, TimeSpan grace) =>
        UsedAt is { } usedAt
        && RevokedAt is null
        && now - usedAt <= grace
        && replacement is { UsedAt: null, RevokedAt: null };

    /// <summary>Uses this token up and returns its replacement.</summary>
    public RefreshToken Rotate(byte[] tokenHash, DateTimeOffset now, TimeSpan idleLifetime)
    {
        var next = Create(UserId, FamilyId, tokenHash, now, idleLifetime, FamilyExpiresAt);

        // The first use keeps its timestamp, so repeated replays cannot extend the grace period.
        UsedAt ??= now;
        ReplacedById = next.Id;
        return next;
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    private static RefreshToken Create(
        Guid userId, Guid familyId, byte[] tokenHash, DateTimeOffset now, TimeSpan idleLifetime, DateTimeOffset familyExpiresAt)
    {
        var idleExpiry = now + idleLifetime;

        return new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = idleExpiry < familyExpiresAt ? idleExpiry : familyExpiresAt,
            FamilyExpiresAt = familyExpiresAt,
        };
    }
}
