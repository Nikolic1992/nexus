using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Administration;

/// <summary>Somebody who may administer the organisation at this moment.</summary>
public sealed record Administrator(Guid UserId, Guid OrganizationId, Access Access);

/// <summary>
/// Decides who may administer whom. Every administrative change starts with <see cref="EnterAsync"/> and asks
/// here before it touches a person or a role, so that the rules exist once.
/// </summary>
public sealed class AccessGuard(IApplicationDbContext db, IAdministrationSql sql)
{
    /// <summary>
    /// Takes the lock on administration and reads what the caller may do now. The permission that the endpoint
    /// checked can be a minute old, and in that time somebody may have taken it away.
    /// </summary>
    public async Task<Administrator> EnterAsync(Guid userId, string permission, CancellationToken cancellationToken)
    {
        await sql.LockAdministrationAsync(cancellationToken);
        return await ReadAsync(userId, permission, cancellationToken);
    }

    /// <summary>The same check without the lock, for pages that only show something.</summary>
    public async Task<Administrator> ReadAsync(Guid userId, string permission, CancellationToken cancellationToken)
    {
        var user = await db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.OrganizationId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new AccessDeniedException("This account is no longer active.");
        var access = await AccessOfAsync(userId, cancellationToken);

        if (!access.May(permission))
        {
            throw new AccessDeniedException("Your role does not include this. Ask an administrator if you need it.");
        }

        return access.Reach == AccessReach.Organization
            ? new Administrator(userId, user.OrganizationId, access)
            : throw new AccessDeniedException("This covers the whole organisation, and your role does not.");
    }

    /// <summary>What somebody has, or would have if they were active.</summary>
    public async Task<Access> AccessOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roles = await db.UserRoles
            .Where(ur => ur.UserId == userId)
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!)
            .ToListAsync(cancellationToken);
        var permissions = await db.UserRoles
            .Where(ur => ur.UserId == userId)
            .Join(db.RolePermissions, ur => ur.RoleId, p => p.RoleId, (_, p) => p.Permission)
            .Distinct()
            .ToListAsync(cancellationToken);

        return Access.Of(roles, permissions);
    }

    /// <summary>Every role with what it amounts to, for comparing many people at once.</summary>
    public async Task<IReadOnlyDictionary<string, Access>> RolesAsync(CancellationToken cancellationToken)
    {
        var roles = await db.Roles
            .Select(r => new { Name = r.Name!, Permissions = db.RolePermissions.Where(p => p.RoleId == r.Id).Select(p => p.Permission).ToList() })
            .ToListAsync(cancellationToken);
        return roles.ToDictionary(r => r.Name, r => Access.Of([r.Name], r.Permissions), StringComparer.Ordinal);
    }

    /// <summary>
    /// Refuses to touch somebody who can do more than the caller. That they are deactivated makes no
    /// difference: they could be activated again.
    /// </summary>
    public static void DemandAuthorityOver(Administrator caller, Access target)
    {
        if (!caller.Access.Covers(target))
        {
            throw new AccessDeniedException("This person has access that you do not have, so you cannot change their account.");
        }
    }

    /// <summary>Nobody hands out what they do not have.</summary>
    public static void DemandMayGrant(Administrator caller, Access granted)
    {
        if (!caller.Access.Covers(granted))
        {
            throw new AccessDeniedException("You can only give access that you have yourself.");
        }
    }

    /// <summary>
    /// Has to come after the change. Without a SuperAdmin, nobody could restore the access of the others.
    /// </summary>
    public async Task EnsureSuperAdminRemainsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(
            u => u.OrganizationId == organizationId
                && u.IsActive
                && db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin)),
            cancellationToken))
        {
            throw new Domain.Exceptions.DomainException(
                "user.last_super_admin", "This is the last active SuperAdmin. Make somebody else one first.");
        }
    }
}
