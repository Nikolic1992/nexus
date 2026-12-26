namespace Nexus.Domain.Entities;

/// <summary>
/// Remembers what a request with an Idempotency-Key produced. It is saved together with that work, so an
/// unfinished record is never visible to anybody else (ADR 0006).
/// </summary>
public sealed class IdempotencyRecord
{
    public const int KeyMaxLength = 64;

    private IdempotencyRecord() { }

    public Guid UserId { get; private set; }

    public string Key { get; private set; } = null!;

    /// <summary>SHA-256 of the operation and the request. A repeat with other content is refused.</summary>
    public byte[] RequestHash { get; private set; } = null!;

    public string ResponseBody { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }
}
