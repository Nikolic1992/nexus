using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

public sealed class Department : Entity, IAuditable
{
    public const int KeyMaxLength = 12;
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 400;

    private Department() { }

    public Guid OrganizationId { get; private set; }

    /// <summary>Short, stable code such as "IT". Unique within the organisation.</summary>
    public string Key { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    /// <summary>Departments are deactivated rather than deleted because tickets keep referring to them.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Concurrency token, sent back by clients.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Department Create(Guid organizationId, string key, string name, string? description = null) => new()
    {
        OrganizationId = organizationId,
        Key = Guard.Text(key, KeyMaxLength, "department.invalid_key", "Department key").ToUpperInvariant(),
        Name = NameText(name),
        Description = DescriptionText(description),
        IsActive = true,
        Version = 1,
    };

    /// <summary>The key stays, because people use it to refer to the department.</summary>
    public void Change(string name, string? description, bool isActive)
    {
        Name = NameText(name);
        Description = DescriptionText(description);
        IsActive = isActive;
        Version++;
    }

    private static string NameText(string value) =>
        Guard.Text(value, NameMaxLength, "department.invalid_name", "Department name");

    private static string? DescriptionText(string? value) => string.IsNullOrWhiteSpace(value)
        ? null
        : Guard.Text(value, DescriptionMaxLength, "department.invalid_description", "Department description");
}
