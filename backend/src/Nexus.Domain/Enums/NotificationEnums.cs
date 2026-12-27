namespace Nexus.Domain.Enums;

/// <summary>What somebody can be told. Each can be switched off by itself.</summary>
public enum NotificationKind
{
    /// <summary>The ticket is yours now.</summary>
    Assigned,
    PriorityChanged,
    Commented,

    /// <summary>A colleague named you in an internal note.</summary>
    Mentioned,
    SlaApproaching,
    SlaBreached,
    Resolved,
}

/// <summary>By which way it reaches people. Another way, such as email, becomes another member.</summary>
public enum NotificationChannel
{
    /// <summary>The notification centre.</summary>
    InApp,
}
