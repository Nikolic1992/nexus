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

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Department Create(Guid organizationId, string key, string name, string? description = null) => new()
    {
        OrganizationId = organizationId,
        Key = Guard.Text(key, KeyMaxLength, "department.invalid_key", "Department key").ToUpperInvariant(),
        Name = Guard.Text(name, NameMaxLength, "department.invalid_name", "Department name"),
        Description = string.IsNullOrWhiteSpace(description)
            ? null
            : Guard.Text(description, DescriptionMaxLength, "department.invalid_description", "Department description"),
        IsActive = true,
    };
}
