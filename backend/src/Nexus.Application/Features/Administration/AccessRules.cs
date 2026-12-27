using Nexus.Application.Identity;

namespace Nexus.Application.Features.Administration;

/// <summary>How far somebody's view reaches. Later members include the ones before.</summary>
public enum AccessReach
{
    /// <summary>What they asked for themselves.</summary>
    Own,

    /// <summary>The departments of their teams.</summary>
    Departments,
    Organization,
}

/// <summary>Everything that a person or a role may do, in a form that can be compared.</summary>
public sealed record Access(IReadOnlySet<string> Permissions, AccessReach Reach, bool IsSuperAdmin)
{
    public static Access Of(IReadOnlyCollection<string> roles, IEnumerable<string> permissions) => new(
        permissions.ToHashSet(StringComparer.Ordinal),
        roles.Count == 0 ? AccessReach.Own : roles.Max(RoleRules.ReachOf),
        roles.Contains(Roles.SuperAdmin));

    /// <summary>
    /// True when the other can do nothing that this one cannot. All rules about who may administer whom come
    /// down to this question (ADR 0011).
    /// </summary>
    public bool Covers(Access other) =>
        Reach >= other.Reach && (IsSuperAdmin || !other.IsSuperAdmin) && other.Permissions.IsSubsetOf(Permissions);

    public bool May(string permission) => Permissions.Contains(permission);
}

/// <summary>What is fixed about the roles. Which permissions each has is data.</summary>
public static class RoleRules
{
    /// <summary>From the most access to the least.</summary>
    public static IReadOnlyList<string> Names { get; } =
        [Roles.SuperAdmin, Roles.Admin, Roles.Manager, Roles.Agent, Roles.Requester];

    /// <summary>
    /// These concern everybody. A role that sees only its departments could otherwise act on people and
    /// tickets that it cannot see.
    /// </summary>
    private static readonly string[] OrganizationWide =
        [Permissions.UsersManage, Permissions.DepartmentsManage, Permissions.SettingsManage, Permissions.AuditRead];

    public static AccessReach ReachOf(string role) => role switch
    {
        Roles.SuperAdmin or Roles.Admin => AccessReach.Organization,
        Roles.Manager or Roles.Agent => AccessReach.Departments,
        _ => AccessReach.Own,
    };

    /// <summary>What a role can be given at all, whoever gives it.</summary>
    public static IReadOnlyList<string> AllowedFor(string role) => role switch
    {
        Roles.SuperAdmin or Roles.Admin => Permissions.All,
        Roles.Manager or Roles.Agent => [.. Permissions.All.Except(OrganizationWide)],
        // Requesters see their own tickets only, and work in no department: neither on tickets nor on articles.
        Roles.Requester => [Permissions.TicketsRead, Permissions.TicketsCreate, Permissions.TicketsReopen],
        _ => [],
    };
}
