namespace Nexus.Application.Identity;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Agent = "Agent";
    public const string Requester = "Requester";

    private static readonly string[] RequesterPermissions =
        [Permissions.TicketsRead, Permissions.TicketsCreate, Permissions.TicketsReopen];

    private static readonly string[] AgentPermissions =
    [
        .. RequesterPermissions,
        Permissions.TicketsUpdate, Permissions.TicketsAssign, Permissions.TicketsClose, Permissions.KnowledgeManage,
    ];

    /// <summary>What each role starts with. Administrators can change it afterwards in the database.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> DefaultPermissions { get; } =
        new Dictionary<string, IReadOnlyList<string>>
        {
            [Requester] = RequesterPermissions,
            [Agent] = AgentPermissions,
            [Manager] = [.. AgentPermissions, Permissions.ReportsRead],
            [Admin] = [.. Permissions.All.Except([Permissions.SettingsManage])],
            [SuperAdmin] = Permissions.All,
        };
}
