using Nexus.Domain.Common;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Entities;

/// <summary>Working minutes for one priority. A missing target is not measured.</summary>
public sealed record SlaTargetTerms(TicketPriority Priority, int? FirstResponseMinutes, int? ResolutionMinutes);

/// <summary>What happens to a ticket whose target is close or missed.</summary>
/// <param name="TeamId">A team of the policy's department.</param>
/// <param name="Priority">Only ever raises the priority.</param>
public sealed record EscalationTerms(SlaKind Kind, EscalationTrigger Trigger, Guid? TeamId, TicketPriority? Priority);

public sealed record SlaPolicyTerms(
    string Name,
    Guid? DepartmentId,
    Guid BusinessHoursId,
    int WarningPercent,
    IReadOnlyList<SlaTargetTerms> Targets,
    IReadOnlyList<EscalationTerms> Escalations);

/// <summary>
/// How quickly tickets have to be answered and resolved. A department has at most one policy, and the one
/// without a department covers all others.
/// </summary>
public sealed class SlaPolicy : Entity, IAuditable
{
    public const int NameMaxLength = 80;
    public const int MaxTargetMinutes = 366 * 24 * 60;
    public const int MaxEscalations = 10;

    private readonly List<SlaTarget> targets = [];
    private readonly List<EscalationRule> escalations = [];

    private SlaPolicy() { }

    public Guid OrganizationId { get; private set; }

    public Guid? DepartmentId { get; private set; }

    public Guid BusinessHoursId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>The share of a target after which its deadline counts as approaching.</summary>
    public int WarningPercent { get; private set; }

    public IReadOnlyCollection<SlaTarget> Targets => targets;

    public IReadOnlyCollection<EscalationRule> Escalations => escalations;

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static SlaPolicy Create(Guid organizationId, SlaPolicyTerms terms)
    {
        var policy = new SlaPolicy { OrganizationId = organizationId };
        policy.Change(terms);
        return policy;
    }

    public void Change(SlaPolicyTerms terms)
    {
        if (terms.WarningPercent is < 1 or > 99)
        {
            throw new DomainException("sla.invalid_warning", "Warn after 1 to 99 per cent of the target.");
        }

        Name = Guard.Text(terms.Name, NameMaxLength, "sla.invalid_name", "Name");
        DepartmentId = terms.DepartmentId;
        BusinessHoursId = terms.BusinessHoursId;
        WarningPercent = terms.WarningPercent;

        targets.RemoveAll(t => terms.Targets.All(n => n.Priority != t.Priority));

        foreach (var next in terms.Targets)
        {
            var target = targets.Find(t => t.Priority == next.Priority);

            if (target is null)
            {
                target = SlaTarget.Create(Id, next.Priority);
                targets.Add(target);
            }

            target.Change(next.FirstResponseMinutes, next.ResolutionMinutes);
        }

        escalations.Clear();
        escalations.AddRange(terms.Escalations.Select((e, index) => EscalationRule.Create(Id, index, e)));
        Version++;
    }

    public int? MinutesFor(TicketPriority priority, SlaKind kind)
    {
        var target = targets.Find(t => t.Priority == priority);
        return kind == SlaKind.FirstResponse ? target?.FirstResponseMinutes : target?.ResolutionMinutes;
    }
}

public sealed class SlaTarget
{
    private SlaTarget() { }

    public Guid PolicyId { get; private set; }

    public TicketPriority Priority { get; private set; }

    public int? FirstResponseMinutes { get; private set; }

    public int? ResolutionMinutes { get; private set; }

    internal static SlaTarget Create(Guid policyId, TicketPriority priority) => new() { PolicyId = policyId, Priority = priority };

    internal void Change(int? firstResponseMinutes, int? resolutionMinutes)
    {
        FirstResponseMinutes = Checked(firstResponseMinutes);
        ResolutionMinutes = Checked(resolutionMinutes);
    }

    private static int? Checked(int? minutes) => minutes is < 1 or > SlaPolicy.MaxTargetMinutes
        ? throw new DomainException("sla.invalid_target", $"A target is 1 to {SlaPolicy.MaxTargetMinutes} minutes long.")
        : minutes;
}

public sealed class EscalationRule : Entity
{
    private EscalationRule() { }

    public Guid PolicyId { get; private set; }

    public int Position { get; private set; }

    public SlaKind Kind { get; private set; }

    public EscalationTrigger Trigger { get; private set; }

    public Guid? TeamId { get; private set; }

    public TicketPriority? Priority { get; private set; }

    internal static EscalationRule Create(Guid policyId, int position, EscalationTerms terms) => new()
    {
        PolicyId = policyId,
        Position = position,
        Kind = terms.Kind,
        Trigger = terms.Trigger,
        TeamId = terms.TeamId,
        Priority = terms.Priority,
    };
}
