namespace Nexus.Application.Identity;

/// <summary>
/// Permissions are constants because each one guards specific endpoints. Which role holds which
/// permission is data, in the role_permissions table.
/// </summary>
public static class Permissions
{
    public const string TicketsRead = "tickets.read";
    public const string TicketsCreate = "tickets.create";
    public const string TicketsUpdate = "tickets.update";
    public const string TicketsAssign = "tickets.assign";
    public const string TicketsDelete = "tickets.delete";
    public const string TicketsClose = "tickets.close";
    public const string TicketsReopen = "tickets.reopen";
    public const string ReportsRead = "reports.read";
    public const string UsersManage = "users.manage";
    public const string DepartmentsManage = "departments.manage";
    public const string SlaManage = "sla.manage";
    public const string SettingsManage = "settings.manage";

    /// <summary>Writing help articles and seeing drafts, in the departments somebody works in.</summary>
    public const string KnowledgeManage = "knowledge.manage";

    /// <summary>Reading the audit log. Works only for roles that see the whole organisation.</summary>
    public const string AuditRead = "audit.read";

    /// <summary>Seeing background work that failed, and having it tried again.</summary>
    public const string OperationsManage = "operations.manage";

    public static IReadOnlyList<string> All { get; } =
    [
        TicketsRead, TicketsCreate, TicketsUpdate, TicketsAssign, TicketsDelete, TicketsClose, TicketsReopen,
        KnowledgeManage, ReportsRead, UsersManage, DepartmentsManage, SlaManage, SettingsManage, AuditRead, OperationsManage,
    ];
}
