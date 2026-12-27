namespace Nexus.Domain.Enums;

/// <summary>What a target is about.</summary>
public enum SlaKind
{
    FirstResponse,
    Resolution,
}

/// <summary>When an escalation runs.</summary>
public enum EscalationTrigger
{
    /// <summary>The warning share of the target has been used up.</summary>
    Approaching,
    Breached,
}

/// <summary>What the automation has to look at.</summary>
public enum AutomationEventKind
{
    TicketChanged,
    SlaApproaching,
    SlaBreached,
}

public enum WorkflowOutcome
{
    Applied,

    /// <summary>The ticket already was as the rule wants it.</summary>
    Unchanged,

    /// <summary>The rule points to something that can no longer be used. The ticket stayed as it was.</summary>
    Failed,
}
