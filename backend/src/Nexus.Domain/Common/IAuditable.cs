namespace Nexus.Domain.Common;

/// <summary>Timestamps are UTC and are written by the persistence layer, never by callers.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }

    DateTimeOffset UpdatedAt { get; }
}
