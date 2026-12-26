namespace Nexus.Domain.Common;

public abstract class Entity
{
    /// <summary>Version 7 UUIDs are time-ordered, so primary key indexes append instead of fragmenting.</summary>
    public Guid Id { get; private set; } = Guid.CreateVersion7();
}
