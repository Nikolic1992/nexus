using Nexus.Application.Features.Messaging;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Audit;

public static class AuditEntities
{
    public const string Ticket = "Ticket";
    public const string User = "User";
    public const string SlaPolicy = "SlaPolicy";
    public const string BusinessHours = "BusinessHours";
    public const string WorkflowRule = "WorkflowRule";
    public const string FailedWork = "FailedWork";
    public const string Role = "Role";
    public const string Department = "Department";
    public const string Team = "Team";
    public const string Category = "Category";
    public const string Settings = "Settings";
    public const string Article = "Article";

    public static IReadOnlyList<string> All { get; } =
        [Ticket, User, Role, Department, Team, Category, Article, SlaPolicy, BusinessHours, WorkflowRule, Settings, FailedWork];
}

public static class AuditActions
{
    public const string UserRegistered = "user.registered";
    public const string UserRenamed = "user.renamed";
    public const string PasswordChanged = "user.password_changed";
    public const string SignedOutEverywhere = "user.signed_out_everywhere";
    public const string UserChanged = "user.changed";
    public const string UserDeactivated = "user.deactivated";
    public const string RoleChanged = "role.changed";
    public const string DepartmentCreated = "department.created";
    public const string DepartmentChanged = "department.changed";
    public const string TeamCreated = "team.created";
    public const string TeamChanged = "team.changed";
    public const string TeamMemberAdded = "team.member_added";
    public const string TeamMemberRemoved = "team.member_removed";
    public const string CategoryCreated = "category.created";
    public const string CategoryChanged = "category.changed";
    public const string SettingsChanged = "settings.changed";
    public const string ArticleCreated = "article.created";
    public const string ArticleChanged = "article.changed";
    public const string ArticleDeleted = "article.deleted";
    public const string SlaPolicyCreated = "sla_policy.created";
    public const string SlaPolicyChanged = "sla_policy.changed";
    public const string SlaPolicyDeleted = "sla_policy.deleted";
    public const string BusinessHoursCreated = "business_hours.created";
    public const string BusinessHoursChanged = "business_hours.changed";
    public const string BusinessHoursDeleted = "business_hours.deleted";
    public const string WorkflowRuleCreated = "workflow_rule.created";
    public const string WorkflowRuleChanged = "workflow_rule.changed";
    public const string WorkflowRuleDeleted = "workflow_rule.deleted";
    public const string WorkRetried = "failed_work.retried";

    /// <summary>What can be filtered by.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        .. TicketEvent.Types,
        UserRegistered, UserRenamed, PasswordChanged, SignedOutEverywhere, UserChanged, UserDeactivated,
        RoleChanged,
        DepartmentCreated, DepartmentChanged,
        TeamCreated, TeamChanged, TeamMemberAdded, TeamMemberRemoved,
        CategoryCreated, CategoryChanged,
        SettingsChanged,
        ArticleCreated, ArticleChanged, ArticleDeleted,
        SlaPolicyCreated, SlaPolicyChanged, SlaPolicyDeleted,
        BusinessHoursCreated, BusinessHoursChanged, BusinessHoursDeleted,
        WorkflowRuleCreated, WorkflowRuleChanged, WorkflowRuleDeleted,
        WorkRetried,
    ];
}

/// <summary>
/// Notes administrative actions in the audit log. Call it before saving, in the transaction of the action:
/// then neither exists without the other.
/// </summary>
/// <remarks>
/// Callers write out the fields that they record. Nothing is taken from entities by itself, because one day
/// that would include a password hash. What happens to tickets comes through <see cref="TicketAuditConsumer"/>.
/// </remarks>
public sealed class AuditTrail(IApplicationDbContext db, TimeProvider timeProvider)
{
    public void Record(
        Guid organizationId, Guid actorId, string action, AuditSubject subject, IReadOnlyList<AuditChange>? changes = null) =>
        db.AuditLog.Add(AuditEntry.Create(organizationId, actorId, action, subject, changes ?? [], timeProvider.GetUtcNow()));
}

/// <summary>The fields of a record as text, for comparing it with itself later.</summary>
internal sealed class AuditFields
{
    private readonly List<(string Name, string? Value)> fields = [];

    /// <summary>Several values may have the same name. Each is then noted by itself when it comes or goes.</summary>
    public AuditFields Add(string name, string? value)
    {
        fields.Add((name, string.IsNullOrEmpty(value) ? null : value));
        return this;
    }

    /// <summary>What differs. Nothing before means created, nothing after means deleted.</summary>
    public static List<AuditChange> Compare(AuditFields? before, AuditFields? after)
    {
        var changes = new List<AuditChange>();
        var (old, now) = (before?.fields ?? [], after?.fields ?? []);

        foreach (var name in old.Concat(now).Select(f => f.Name).Distinct())
        {
            var gone = old.Where(f => f.Name == name).Select(f => f.Value).Except(now.Where(f => f.Name == name).Select(f => f.Value)).ToList();
            var added = now.Where(f => f.Name == name).Select(f => f.Value).Except(old.Where(f => f.Name == name).Select(f => f.Value)).ToList();

            for (var i = 0; i < Math.Max(gone.Count, added.Count); i++)
            {
                var (from, to) = (gone.ElementAtOrDefault(i), added.ElementAtOrDefault(i));

                if (from != to)
                {
                    changes.Add(new AuditChange(name, from, to));
                }
            }
        }

        return changes;
    }
}
