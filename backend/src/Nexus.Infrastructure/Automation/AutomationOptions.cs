using System.ComponentModel.DataAnnotations;

namespace Nexus.Infrastructure.Automation;

/// <summary>The background jobs: SLA targets, escalations, workflow rules, delivery of events, and cleaning up.</summary>
public sealed class AutomationOptions
{
    public const string SectionName = "Automation";

    /// <summary>Whether this instance runs them. Any number of instances may.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The pause between two passes, and so roughly how late a missed deadline is noticed.</summary>
    [Range(1, 3_600)]
    public int IntervalSeconds { get; init; } = 5;
}

/// <summary>
/// How long rows are kept that nothing needs any more. The history of tickets and the audit log are not
/// among them: nothing ever deletes those.
/// </summary>
public sealed class CleanupOptions
{
    public const string SectionName = "Cleanup";

    [Range(1, 1_440)]
    public int IntervalMinutes { get; init; } = 60;

    /// <summary>Delivered messages, for looking into what happened lately.</summary>
    [Range(1, 365)]
    public int DeliveredMessageDays { get; init; } = 7;

    /// <summary>What workflow rules did. The last run of each rule stays, because its page shows it.</summary>
    [Range(1, 3_650)]
    public int RuleRunDays { get; init; } = 90;

    /// <summary>What people were told, read or not. The tickets themselves keep their history.</summary>
    [Range(1, 3_650)]
    public int NotificationDays { get; init; } = 90;
}
