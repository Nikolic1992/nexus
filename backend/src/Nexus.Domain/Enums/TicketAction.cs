namespace Nexus.Domain.Enums;

/// <summary>What a history entry records.</summary>
public enum TicketAction
{
    Created,
    Edited,
    PriorityChanged,
    AssignmentChanged,
    StatusChanged,
    CommentAdded,
    AttachmentAdded,
    RelatedTicketAdded,
    RelatedTicketRemoved,
    Deleted,

    // Written by the automation, and internal: what follows is about targets and rules, not about the request.
    SlaApproaching,
    SlaBreached,
    Escalated,
    RuleApplied,
    AutomationFailed,
}
