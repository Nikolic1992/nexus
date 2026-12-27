using System.Text.Json.Serialization;
using Nexus.Application.Features.Sla;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

public sealed record NamedReference(Guid Id, string Name);

public sealed record PersonReference(Guid Id, string DisplayName);

public sealed record RequesterReference(Guid Id, string DisplayName, string Email);

/// <param name="Sla">Null for people who do not work on the ticket, and when no policy covers it.</param>
/// <param name="Version">What a bulk change of selected tickets sends back.</param>
public sealed record TicketListItem(
    Guid Id,
    string Number,
    string Subject,
    TicketStatus Status,
    TicketPriority Priority,
    NamedReference Department,
    NamedReference? Team,
    PersonReference Requester,
    PersonReference? Assignee,
    DateTimeOffset? DueAt,
    TicketSla? Sla,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version);

/// <param name="Sla">The targets of the ticket. Null for people who do not work on it.</param>
/// <param name="AllowedStatuses">Where the ticket can go next, reduced to what the caller may do.</param>
public sealed record TicketDetail(
    Guid Id,
    string Number,
    string Subject,
    string Description,
    TicketStatus Status,
    TicketPriority Priority,
    NamedReference Department,
    NamedReference? Team,
    NamedReference? Category,
    RequesterReference Requester,
    PersonReference? Assignee,
    DateTimeOffset? DueAt,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset? ClosedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    IReadOnlyList<string> Tags,
    IReadOnlyList<RelatedTicketItem> RelatedTickets,
    IReadOnlyList<TicketAttachmentItem> Attachments,
    IReadOnlyList<SlaTargetItem>? Sla,
    bool IsWatching,
    IReadOnlyList<TicketStatus> AllowedStatuses,
    TicketAbilities Abilities);

/// <summary>What the caller may do with this ticket now. For showing controls; every endpoint checks again.</summary>
public sealed record TicketAbilities(bool Edit, bool Assign, bool Reply, bool WriteNotes, bool Delete);

public sealed record RelatedTicketItem(Guid Id, string Number, string Subject, TicketStatus Status);

public sealed record TicketAttachmentItem(
    Guid Id,
    Guid? CommentId,
    string FileName,
    string ContentType,
    long SizeBytes,
    bool IsInternal,
    PersonReference UploadedBy,
    DateTimeOffset CreatedAt);

public sealed record TicketCommentItem(
    Guid Id, PersonReference Author, string Body, bool IsInternal, DateTimeOffset CreatedAt);

/// <param name="Actor">Null for what NEXUS did by itself.</param>
public sealed record TicketHistoryItem(
    Guid Id,
    PersonReference? Actor,
    TicketAction Action,
    bool IsInternal,
    IReadOnlyList<TicketChange> Changes,
    DateTimeOffset OccurredAt);

/// <param name="RequesterId">On whose behalf. The caller when omitted.</param>
public sealed record CreateTicketRequest(
    string Subject,
    string Description,
    Guid DepartmentId,
    Guid? CategoryId = null,
    TicketPriority Priority = TicketPriority.Medium,
    Guid? RequesterId = null,
    Guid? TeamId = null,
    Guid? AssigneeId = null,
    DateTimeOffset? DueAt = null,
    IReadOnlyList<string>? Tags = null);

/// <summary>
/// Fields that are left out stay as they are. The category and the due date can also be cleared, so for
/// those two "null" and "absent" mean different things.
/// </summary>
public sealed record UpdateTicketRequest
{
    public int Version { get; init; }

    public string? Subject { get; init; }

    public string? Description { get; init; }

    public TicketPriority? Priority { get; init; }

    public IReadOnlyList<string>? Tags { get; init; }

    public Guid? CategoryId
    {
        get;
        init
        {
            field = value;
            HasCategoryId = true;
        }
    }

    public DateTimeOffset? DueAt
    {
        get;
        init
        {
            field = value;
            HasDueAt = true;
        }
    }

    [JsonIgnore]
    public bool HasCategoryId { get; private init; }

    [JsonIgnore]
    public bool HasDueAt { get; private init; }
}

/// <summary>
/// The complete placement: leaving out the team or the assignee clears it. The department may be left out
/// when it does not change or when the team determines it.
/// </summary>
public sealed record AssignTicketRequest(
    int Version, Guid? DepartmentId = null, Guid? TeamId = null, Guid? AssigneeId = null);

public sealed record ChangeTicketStatusRequest(int Version, TicketStatus Status);

/// <param name="Mentions">
/// Colleagues to tell about an internal note. They need to work in the ticket's department.
/// </param>
public sealed record AddCommentRequest(string Body, bool IsInternal = false, IReadOnlyList<Guid>? Mentions = null)
{
    public const int MaxMentions = 20;
}

/// <param name="Number">For example "NEX-000128".</param>
public sealed record AddRelatedTicketRequest(string Number);
