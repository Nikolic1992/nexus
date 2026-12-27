namespace Nexus.Domain.Entities;

/// <summary>One field before and after, as text that a person can read.</summary>
public sealed record AuditChange(string Field, string? From, string? To);

/// <summary>
/// That somebody did something, and to what. Rows are only ever added; the database refuses to change or
/// delete one. There are no foreign keys, because an entry has to outlive what it describes, and names are
/// written as they were at the time.
/// </summary>
public sealed class AuditEntry
{
    public const int ActionMaxLength = 80;
    public const int EntityTypeMaxLength = 40;
    public const int EntityNameMaxLength = 200;

    private AuditEntry() { }

    /// <summary>For an entry that came from a history entry or a message, the identifier of that. It cannot be added twice.</summary>
    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Nobody for what NEXUS did by itself.</summary>
    public Guid? ActorId { get; private set; }

    /// <summary>The entity and what happened to it, such as "sla_policy.changed".</summary>
    public string Action { get; private set; } = null!;

    public string EntityType { get; private set; } = null!;

    public Guid EntityId { get; private set; }

    public string? EntityName { get; private set; }

    public IReadOnlyList<AuditChange> Changes { get; private set; } = [];

    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditEntry Create(
        Guid organizationId,
        Guid? actorId,
        string action,
        AuditSubject subject,
        IReadOnlyList<AuditChange> changes,
        DateTimeOffset occurredAt,
        Guid? sourceId = null) => new()
        {
            Id = sourceId ?? Guid.CreateVersion7(),
            OrganizationId = organizationId,
            ActorId = actorId,
            Action = action,
            EntityType = subject.Type,
            EntityId = subject.Id,
            EntityName = subject.Name is { Length: > EntityNameMaxLength } name ? name[..EntityNameMaxLength] : subject.Name,
            Changes = changes,
            OccurredAt = occurredAt,
        };
}

/// <summary>What an audit entry is about.</summary>
/// <param name="Name">What people call it: a ticket's number, a policy's name.</param>
public sealed record AuditSubject(string Type, Guid Id, string? Name);
