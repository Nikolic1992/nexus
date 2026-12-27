using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>
/// A group of agents inside a department. Membership also decides which departments someone belongs to,
/// and so which tickets they see (ADR 0007).
/// </summary>
public sealed class Team : Entity, IAuditable
{
    public const int NameMaxLength = 80;

    private Team() { }

    public Guid DepartmentId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Teams are deactivated rather than deleted because tickets keep referring to them.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Concurrency token, sent back by clients.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Team Create(Guid departmentId, string name) => new()
    {
        DepartmentId = departmentId,
        Name = NameText(name),
        IsActive = true,
        Version = 1,
    };

    /// <summary>A team stays in its department. Moving it would show its members the tickets of another one.</summary>
    public void Change(string name, bool isActive)
    {
        Name = NameText(name);
        IsActive = isActive;
        Version++;
    }

    private static string NameText(string value) => Guard.Text(value, NameMaxLength, "team.invalid_name", "Team name");
}

public sealed class TeamMember
{
    private TeamMember() { }

    public Guid TeamId { get; private set; }

    public Guid UserId { get; private set; }

    public static TeamMember Create(Guid teamId, Guid userId) => new() { TeamId = teamId, UserId = userId };
}
