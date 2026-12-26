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
}
