using Nexus.Domain.Common;
using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Entities;

/// <summary>
/// The tenant root. NEXUS runs a single organisation today; rows that would need isolating in a
/// multi-tenant deployment already carry its identifier.
/// </summary>
public sealed class Organization : Entity, IAuditable
{
    public const int NameMaxLength = 120;
    public const int SlugMaxLength = 60;
    public const int TimeZoneIdMaxLength = 64;

    private Organization() { }

    public string Name { get; private set; } = null!;

    public string Slug { get; private set; } = null!;

    /// <summary>IANA identifier. Business hours, days in filters and reports follow it.</summary>
    public string TimeZoneId { get; private set; } = null!;

    /// <summary>Concurrency token, sent back by clients.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Organization Create(string name, string slug, string timeZoneId) => new()
    {
        Name = Guard.Text(name, NameMaxLength, "organization.invalid_name", "Organisation name"),
        Slug = Guard.Text(slug, SlugMaxLength, "organization.invalid_slug", "Organisation slug").ToLowerInvariant(),
        TimeZoneId = KnownTimeZone(timeZoneId),
        Version = 1,
    };

    /// <summary>Moves the working hours of every open ticket, so the caller has to bring the targets in line.</summary>
    public void ChangeTimeZone(string timeZoneId)
    {
        TimeZoneId = KnownTimeZone(timeZoneId);
        Version++;
    }

    public static bool IsKnownTimeZone(string timeZoneId) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone) && zone.HasIanaId;

    private static string KnownTimeZone(string timeZoneId) => IsKnownTimeZone(timeZoneId)
        ? timeZoneId
        : throw new DomainException("organization.invalid_time_zone", $"'{timeZoneId}' is not a known IANA time zone.");
}
