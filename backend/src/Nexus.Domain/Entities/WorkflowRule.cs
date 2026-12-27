using Nexus.Domain.Common;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Entities;

/// <summary>The parts of a ticket that rules look at.</summary>
public sealed record RuleFacts(Guid DepartmentId, Guid? CategoryId, TicketPriority Priority);

/// <param name="Position">Rules run in this order, so a later one has the last word.</param>
/// <param name="Priorities">Any of these. Empty for every priority.</param>
/// <param name="TeamId">A team of <paramref name="DepartmentId"/>.</param>
/// <param name="AssigneeId">A member of <paramref name="TeamId"/>.</param>
/// <param name="SetPriority">The new priority.</param>
public sealed record WorkflowRuleTerms(
    string Name,
    bool IsActive,
    int Position,
    Guid? DepartmentId,
    Guid? CategoryId,
    IReadOnlyList<TicketPriority> Priorities,
    Guid? TeamId,
    Guid? AssigneeId,
    TicketPriority? SetPriority);

/// <summary>
/// "If a ticket is like this, do that." Runs when a person opens a ticket or changes it so that the
/// conditions begin to hold. What rules change does not start rules, so they cannot chase each other.
/// </summary>
public sealed class WorkflowRule : Entity, IAuditable
{
    public const int NameMaxLength = 80;
    public const int MaxPosition = 1_000;

    private WorkflowRule() { }

    public Guid OrganizationId { get; private set; }

    public string Name { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public int Position { get; private set; }

    public Guid? DepartmentId { get; private set; }

    public Guid? CategoryId { get; private set; }

    public IReadOnlyList<TicketPriority> Priorities { get; private set; } = [];

    public Guid? TeamId { get; private set; }

    public Guid? AssigneeId { get; private set; }

    public TicketPriority? SetPriority { get; private set; }

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static WorkflowRule Create(Guid organizationId, WorkflowRuleTerms terms)
    {
        var rule = new WorkflowRule { OrganizationId = organizationId };
        rule.Change(terms);
        return rule;
    }

    public void Change(WorkflowRuleTerms terms)
    {
        if (terms is { DepartmentId: null, CategoryId: null, Priorities.Count: 0 })
        {
            throw new DomainException("workflow.no_condition", "Choose at least one condition.");
        }

        if (terms is { TeamId: null, SetPriority: null })
        {
            throw new DomainException("workflow.no_action", "Choose at least one action.");
        }

        // Moving a ticket to another department changes who can read it. A rule never does that.
        if ((terms.TeamId is not null && terms.DepartmentId is null) || (terms.AssigneeId is not null && terms.TeamId is null))
        {
            throw new DomainException(
                "workflow.incomplete_action", "Assigning needs a department condition, and a person also needs a team.");
        }

        Name = Guard.Text(terms.Name, NameMaxLength, "workflow.invalid_name", "Name");
        IsActive = terms.IsActive;
        Position = terms.Position;
        DepartmentId = terms.DepartmentId;
        CategoryId = terms.CategoryId;
        Priorities = [.. terms.Priorities.Distinct().Order()];
        TeamId = terms.TeamId;
        AssigneeId = terms.AssigneeId;
        SetPriority = terms.SetPriority;
        Version++;
    }

    public bool Matches(RuleFacts ticket) =>
        (DepartmentId is null || DepartmentId == ticket.DepartmentId)
        && (CategoryId is null || CategoryId == ticket.CategoryId)
        && (Priorities.Count == 0 || Priorities.Contains(ticket.Priority));

    /// <summary>
    /// True when the change is what made the conditions hold. A ticket that a person moves on afterwards is
    /// therefore not pulled back by its next edit.
    /// </summary>
    public bool BeginsToMatch(RuleFacts? before, RuleFacts after) =>
        Matches(after) && (before is null || !Matches(before));
}

/// <summary>That a rule ran on a ticket, and what came of it. Written together with the change.</summary>
public sealed class WorkflowExecution : Entity
{
    public const int DetailMaxLength = 300;

    private WorkflowExecution() { }

    public Guid RuleId { get; private set; }

    public Guid TicketId { get; private set; }

    /// <summary>The event that started it. Together with the rule it is unique, so nothing can run twice.</summary>
    public Guid EventId { get; private set; }

    public WorkflowOutcome Outcome { get; private set; }

    /// <summary>Why it failed.</summary>
    public string? Detail { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static WorkflowExecution Create(
        Guid ruleId, AutomationEvent cause, WorkflowOutcome outcome, string? detail, DateTimeOffset now) => new()
        {
            RuleId = ruleId,
            TicketId = cause.TicketId,
            EventId = cause.Id,
            Outcome = outcome,
            Detail = detail,
            OccurredAt = now,
        };
}
