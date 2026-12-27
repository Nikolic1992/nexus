using Microsoft.AspNetCore.Identity;
using Nexus.Domain.Common;

namespace Nexus.Application.Identity;

/// <summary>
/// Lives here rather than in Domain because it inherits from ASP.NET Core Identity, and Domain
/// references nothing. Domain entities refer to users by identifier only.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>, IAuditable
{
    public const int EmailMaxLength = 254;
    public const int DisplayNameMaxLength = 80;

    private ApplicationUser() { }

    public Guid OrganizationId { get; private set; }

    public string DisplayName { get; private set; } = null!;

    /// <summary>Users are deactivated rather than deleted because tickets and audit records refer to them.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Raised when an administrator changes the role or the state. Signing in or renaming leaves it alone.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ApplicationUser Create(Guid organizationId, string email, string displayName) => new()
    {
        Id = Guid.CreateVersion7(),
        OrganizationId = organizationId,
        // Identity requires a user name. People sign in with their email address, so both are the same.
        UserName = email.Trim(),
        Email = email.Trim(),
        DisplayName = displayName.Trim(),
        IsActive = true,
        Version = 1,
    };

    public void Rename(string displayName) => DisplayName = displayName.Trim();

    /// <summary>For the use case that also ends the sessions, changes the role and releases the tickets.</summary>
    internal void Administer(bool isActive)
    {
        IsActive = isActive;
        Version++;
    }
}
