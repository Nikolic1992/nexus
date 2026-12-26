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

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static TicketCategory Create(Guid departmentId, string name) => new()
    {
        DepartmentId = departmentId,
        Name = Guard.Text(name, NameMaxLength, "category.invalid_name", "Category name"),
        IsActive = true,
    };
}
