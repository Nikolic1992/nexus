namespace Nexus.Infrastructure.Persistence;

/// <summary>Accounts that "--seed" creates. Passwords come from configuration and are never defaulted.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>When set, creates one demonstration account per role with this password. Leave empty when hosting.</summary>
    public string? DemoPassword { get; init; }

    /// <summary>The first real administrator of a hosted installation. Needs <see cref="AdminPassword"/>.</summary>
    public string? AdminEmail { get; init; }

    public string? AdminPassword { get; init; }
}
