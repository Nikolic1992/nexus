using Microsoft.AspNetCore.Identity;

namespace Nexus.Application.Identity;

public sealed class ApplicationRole : IdentityRole<Guid>
{
    private ApplicationRole() { }

    /// <summary>Raised with every change to the role's permissions.</summary>
    public int Version { get; private set; }

    public static ApplicationRole Create(string name) => new() { Id = Guid.CreateVersion7(), Name = name, Version = 1 };

    internal void MarkChanged() => Version++;
}

public sealed class RolePermission
{
    public const int PermissionMaxLength = 64;

    private RolePermission() { }

    public Guid RoleId { get; private set; }

    /// <summary>One of the constants in <see cref="Permissions"/>.</summary>
    public string Permission { get; private set; } = null!;

    public static RolePermission Create(Guid roleId, string permission) => new() { RoleId = roleId, Permission = permission };
}
