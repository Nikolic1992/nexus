using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>Belongs to a department, because "Payroll" means nothing to IT.</summary>
public sealed class TicketCategory : Entity, IAuditable
{
    public const int NameMaxLength = 80;

    private TicketCategory() { }

    public Guid DepartmentId { get; private set; }

    public string Name { get; private set; } = null!;

    public bool IsActive { get; private set; }

    /// <summary>Concurrency token, sent back by clients.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static TicketCategory Create(Guid departmentId, string name) => new()
    {
        DepartmentId = departmentId,
        Name = NameText(name),
        IsActive = true,
        Version = 1,
    };

    /// <summary>Tickets keep a category that is no longer active. It only cannot be chosen any more.</summary>
    public void Change(string name, bool isActive)
    {
        Name = NameText(name);
        IsActive = isActive;
        Version++;
    }

    private static string NameText(string value) => Guard.Text(value, NameMaxLength, "category.invalid_name", "Category name");
}
