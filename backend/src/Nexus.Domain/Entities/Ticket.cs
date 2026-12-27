using System.Globalization;
using Nexus.Domain.Common;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Entities;

public sealed record NewTicket(
    Guid OrganizationId,
    Guid RequesterId,
    Guid DepartmentId,
    Guid? TeamId,
    Guid? AssigneeId,
    Guid? CategoryId,
    string Subject,
    string Description,
    TicketPriority Priority,
    DateTimeOffset? DueAt,
    IReadOnlyCollection<Tag> Tags);

/// <summary>The complete set of descriptive fields after an edit. The category name is for the history.</summary>
public sealed record TicketEdit(
    string Subject,
    string Description,
    TicketPriority Priority,
    Guid? CategoryId,
    string? CategoryName,
    DateTimeOffset? DueAt,
    IReadOnlyCollection<Tag> Tags);

public sealed record TicketPlacement(Guid DepartmentId, Guid? TeamId, Guid? AssigneeId);

/// <summary>Names as they are now, for the history. The ticket itself holds only identifiers.</summary>
public sealed record PlacementNames(string Department, string? Team, string? Assignee, string? Category);

/// <summary>
/// Every change goes through a method that raises <see cref="Version"/> and writes the history entry, so a
/// change without a record cannot be saved. The automation changes a priority or a placement without an actor.
/// </summary>
public sealed class Ticket : Entity, IAuditable
{
    public const int SubjectMaxLength = 160;
    public const int DescriptionMaxLength = 20_000;
    public const int MaxTags = 10;

    private readonly List<Tag> tags = [];
    private readonly List<TicketHistoryEntry> history = [];
    private readonly List<TicketAssignment> assignments = [];

    private Ticket() { }

    public Guid OrganizationId { get; private set; }

    /// <summary>Filled by a database sequence (ADR 0005). Zero until the ticket is saved.</summary>
    public long Number { get; private set; }

    public string Subject { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public TicketStatus Status { get; private set; }

    public TicketPriority Priority { get; private set; }

    public Guid RequesterId { get; private set; }

    public Guid DepartmentId { get; private set; }

    public Guid? TeamId { get; private set; }

    public Guid? AssigneeId { get; private set; }

    public Guid? CategoryId { get; private set; }

    public DateTimeOffset? DueAt { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Concurrency token, sent back by clients. Replies and notes do not change it (ADR 0005).</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The last change or public reply. An internal note does not move it, because requesters can see it.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<Tag> Tags => tags;

    /// <summary>Entries added by this unit of work. Earlier ones are not loaded with the ticket.</summary>
    public IReadOnlyCollection<TicketHistoryEntry> History => history;

    public IReadOnlyCollection<TicketAssignment> Assignments => assignments;

    public static Ticket Create(NewTicket details, Guid actorId, DateTimeOffset now)
    {
        var ticket = new Ticket
        {
            OrganizationId = details.OrganizationId,
            RequesterId = details.RequesterId,
            DepartmentId = details.DepartmentId,
            TeamId = details.TeamId,
            AssigneeId = details.AssigneeId,
            CategoryId = details.CategoryId,
            Subject = SubjectText(details.Subject),
            Description = DescriptionText(details.Description),
            Priority = details.Priority,
            Status = TicketStatus.New,
            DueAt = details.DueAt,
            Version = 1,
        };

        ticket.SetTags(details.Tags);
        ticket.StartAssignment(now);
        ticket.Record(TicketAction.Created, actorId, now, []);
        return ticket;
    }

    /// <summary>Returns false when nothing differs. The version then stays the same and nothing is recorded.</summary>
    public bool Edit(TicketEdit edit, string? currentCategoryName, Guid? actorId, DateTimeOffset now)
    {
        EnsureNotClosed();

        var changes = new List<TicketChange>();
        var subject = SubjectText(edit.Subject);
        var description = DescriptionText(edit.Description);
        var priority = new TicketChange("priority", Priority.ToString(), edit.Priority.ToString());

        AddIfChanged(changes, "subject", Subject, subject);
        AddIfChanged(changes, "description", Description, description);
        AddIfChanged(changes, "dueAt", Timestamp(DueAt), Timestamp(edit.DueAt));
        AddIfChanged(changes, "tags", TagList(tags), TagList(edit.Tags));

        if (CategoryId != edit.CategoryId)
        {
            changes.Add(new TicketChange("category", currentCategoryName, edit.CategoryName));
        }

        if (changes.Count == 0 && priority.From == priority.To)
        {
            return false;
        }

        // Priority has an entry of its own: it is what people look for in the history.
        if (priority.From != priority.To)
        {
            Record(TicketAction.PriorityChanged, actorId, now, [priority]);
        }

        if (changes.Count > 0)
        {
            Record(TicketAction.Edited, actorId, now, changes);
        }

        Subject = subject;
        Description = description;
        Priority = edit.Priority;
        CategoryId = edit.CategoryId;
        DueAt = edit.DueAt;
        SetTags(edit.Tags);
        Version++;
        return true;
    }

    /// <summary>Returns false when the ticket already has this priority.</summary>
    public bool ChangePriority(TicketPriority priority, Guid? actorId, DateTimeOffset now) =>
        // The names are for the history of a category that changes, which this one does not.
        Edit(new TicketEdit(Subject, Description, priority, CategoryId, null, DueAt, tags), null, actorId, now);

    /// <summary>
    /// Assigns the ticket, or transfers it to another team. A category belongs to one department, so moving
    /// to another department clears it. Returns false when nothing differs.
    /// </summary>
    public bool Place(TicketPlacement target, PlacementNames before, PlacementNames after, Guid? actorId, DateTimeOffset now)
    {
        EnsureNotClosed();

        var changes = new List<TicketChange>();

        if (DepartmentId != target.DepartmentId)
        {
            changes.Add(new TicketChange("department", before.Department, after.Department));

            if (CategoryId is not null)
            {
                changes.Add(new TicketChange("category", before.Category, null));
                CategoryId = null;
            }
        }

        if (TeamId != target.TeamId)
        {
            changes.Add(new TicketChange("team", before.Team, after.Team));
        }

        var assigneeChanged = AssigneeId != target.AssigneeId;

        if (assigneeChanged)
        {
            changes.Add(new TicketChange("assignee", before.Assignee, after.Assignee));
        }

        if (changes.Count == 0)
        {
            return false;
        }

        DepartmentId = target.DepartmentId;
        TeamId = target.TeamId;
        AssigneeId = target.AssigneeId;

        if (assigneeChanged)
        {
            assignments.Find(a => a.EndedAt is null)?.End(now);
            StartAssignment(now);
        }

        Record(TicketAction.AssignmentChanged, actorId, now, changes);
        Version++;
        return true;
    }

    public void ChangeStatus(TicketStatus target, Guid actorId, DateTimeOffset now)
    {
        if (!TicketStatusTransitions.From(Status).Contains(target))
        {
            throw new DomainException(
                "ticket.invalid_transition", $"A ticket that is {Words(Status)} cannot be changed to {Words(target)}.");
        }

        Record(TicketAction.StatusChanged, actorId, now, [new TicketChange("status", Status.ToString(), target.ToString())]);
        Status = target;
        Version++;

        switch (target)
        {
            case TicketStatus.Resolved:
                ResolvedAt = now;
                break;
            case TicketStatus.Closed:
                ClosedAt = now;
                break;
            case TicketStatus.Reopened:
                ResolvedAt = null;
                ClosedAt = null;
                break;
        }
    }

    /// <summary>The row stays, because history refers to it. No query returns it any more.</summary>
    public void Delete(Guid actorId, DateTimeOffset now)
    {
        Record(TicketAction.Deleted, actorId, now, []);
        DeletedAt = now;
        Version++;
    }

    public void EnsureNotClosed()
    {
        if (Status == TicketStatus.Closed)
        {
            throw Closed();
        }
    }

    public static DomainException Closed() => new("ticket.closed", "This ticket is closed. Reopen it to make changes.");

    private void Record(TicketAction action, Guid? actorId, DateTimeOffset now, IReadOnlyList<TicketChange> changes) =>
        history.Add(TicketHistoryEntry.Create(Id, actorId, action, now, changes));

    private void StartAssignment(DateTimeOffset now)
    {
        if (AssigneeId is { } assigneeId)
        {
            assignments.Add(TicketAssignment.Start(Id, assigneeId, now));
        }
    }

    private void SetTags(IReadOnlyCollection<Tag> next)
    {
        if (next.Count > MaxTags)
        {
            throw new DomainException("ticket.too_many_tags", $"A ticket can have at most {MaxTags} tags.");
        }

        tags.RemoveAll(tag => next.All(n => n.Id != tag.Id));
        tags.AddRange(next.Where(n => tags.TrueForAll(tag => tag.Id != n.Id)).ToList());
    }

    private static string SubjectText(string value) =>
        Guard.Text(value, SubjectMaxLength, "ticket.invalid_subject", "Subject");

    private static string DescriptionText(string value) =>
        Guard.Text(value, DescriptionMaxLength, "ticket.invalid_description", "Description");

    private static void AddIfChanged(List<TicketChange> changes, string field, string? from, string? to)
    {
        if (from != to)
        {
            changes.Add(new TicketChange(field, from, to));
        }
    }

    private static string? Timestamp(DateTimeOffset? value) =>
        value?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string? TagList(IEnumerable<Tag> tags) =>
        string.Join(", ", tags.Select(t => t.Name).Order(StringComparer.Ordinal)) is { Length: > 0 } list ? list : null;

    /// <summary>"PendingCustomer" becomes "pending customer".</summary>
    private static string Words(TicketStatus status) =>
        string.Concat(status.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? $" {c}" : $"{c}")).ToLowerInvariant();
}
