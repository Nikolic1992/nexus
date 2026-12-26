using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

public sealed class Tag : Entity
{
    public const int NameMaxLength = 30;

    private Tag() { }

    public Guid OrganizationId { get; private set; }

    /// <summary>Lower case, so that "VPN" and "vpn" are one tag.</summary>
    public string Name { get; private set; } = null!;

    public static Tag Create(Guid organizationId, string name) => new()
    {
        OrganizationId = organizationId,
        Name = Guard.Text(Normalize(name), NameMaxLength, "tag.invalid_name", "Tag"),
    };

    public static string Normalize(string name) => name.Trim().ToLowerInvariant();
}
