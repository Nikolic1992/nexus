using System.ComponentModel.DataAnnotations;

namespace Nexus.Infrastructure.Automation;

/// <summary>The background jobs for SLA targets, escalations and workflow rules.</summary>
public sealed class AutomationOptions
{
    public const string SectionName = "Automation";

    /// <summary>Whether this instance runs them. Any number of instances may.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The pause between two passes, and so roughly how late a missed deadline is noticed.</summary>
    [Range(1, 3_600)]
    public int IntervalSeconds { get; init; } = 5;
}
