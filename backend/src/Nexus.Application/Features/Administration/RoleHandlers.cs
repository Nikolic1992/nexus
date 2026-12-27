using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.Application.Features.Administration;

/// <param name="Reach">How far the role sees. Fixed, and not a permission.</param>
/// <param name="Allowed">The permissions that it can be given at all.</param>
/// <param name="People">Active people of the organisation who have it.</param>
/// <param name="MayGrant">Whether the caller can give this role to somebody.</param>
/// <param name="MayChange">Whether the caller can change its permissions.</param>
public sealed record RoleItem(
    string Name,
    AccessReach Reach,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Allowed,
    int People,
    int Version,
    bool MayGrant,
    bool MayChange);

/// <param name="Permissions">All that the role has from now on.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoleRequest(IReadOnlyList<string> Permissions, int Version);

internal sealed class RoleRequestValidator : AbstractValidator<RoleRequest>
{
    public RoleRequestValidator() => RuleFor(r => r.Permissions)
        .Must(list => list is not null && list.All(Permissions.All.Contains)).WithMessage("Unknown permission.");
}

/// <summary>
/// The five roles and what each may do. Roles belong to the installation, not to an organisation; NEXUS runs
/// one (ADR 0011).
/// </summary>
public sealed class RoleHandler(
    IApplicationDbContext db, AccessGuard guard, IUserAccessReader accessReader, AuditTrail audit)
{
    public async Task<IReadOnlyList<RoleItem>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var caller = await guard.ReadAsync(userId, Permissions.UsersManage, cancellationToken);
        return await ToItemsAsync(caller, cancellationToken);
    }

    public async Task<RoleItem> ReplaceAsync(
        Guid userId, string name, RoleRequest request, CancellationToken cancellationToken)
    {
        var (item, holders) = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var caller = await guard.EnterAsync(userId, Permissions.SettingsManage, ct);
                var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == name, ct) ?? throw new NotFoundException();
                var held = await db.RolePermissions.Where(p => p.RoleId == role.Id).ToListAsync(ct);
                Check(caller, name, held.ConvertAll(p => p.Permission), request.Permissions);

                if (await db.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.RoleId == role.Id, ct))
                {
                    throw new AccessDeniedException("You have this role yourself. Somebody with another role has to change it.");
                }

                VersionCheck.Ensure(role.Version, request.Version);

                db.RolePermissions.RemoveRange(held.Where(p => !request.Permissions.Contains(p.Permission)));
                db.RolePermissions.AddRange(request.Permissions
                    .Distinct()
                    .Except(held.Select(p => p.Permission))
                    .Select(p => RolePermission.Create(role.Id, p)));
                role.MarkChanged();
                audit.Record(
                    caller.OrganizationId, userId, AuditActions.RoleChanged, new AuditSubject(AuditEntities.Role, role.Id, name),
                    AuditFields.Compare(Describe(held.Select(p => p.Permission)), Describe(request.Permissions)));
                await db.SaveChangesAsync(ct);

                return (
                    (await ToItemsAsync(caller, ct)).Single(r => r.Name == name),
                    await db.UserRoles.Where(ur => ur.RoleId == role.Id).Select(ur => ur.UserId).ToListAsync(ct));
            },
            cancellationToken);

        // After the commit. Everybody with the role gets the new permissions with their next request.
        await accessReader.ForgetAsync(holders, cancellationToken);
        return item;
    }

    private static void Check(
        Administrator caller, string role, IReadOnlyCollection<string> before, IReadOnlyCollection<string> after)
    {
        if (role == Roles.SuperAdmin)
        {
            throw new DomainException("role.fixed", "SuperAdmin always has every permission, so that somebody can repair the others.");
        }

        AccessGuard.DemandAuthorityOver(caller, Access.Of([role], before));
        AccessGuard.DemandMayGrant(caller, Access.Of([role], after));
        var refused = after.Except(before).Except(RoleRules.AllowedFor(role)).ToList();

        if (refused.Count > 0)
        {
            // What the role already has may stay, however it got there.
            throw new RequestValidationException("permissions", $"This role cannot be given: {string.Join(", ", refused)}.");
        }
    }

    private static AuditFields Describe(IEnumerable<string> permissions)
    {
        var fields = new AuditFields();

        foreach (var permission in permissions.Order(StringComparer.Ordinal))
        {
            fields.Add("permission", permission);
        }

        return fields;
    }

    private async Task<List<RoleItem>> ToItemsAsync(Administrator caller, CancellationToken cancellationToken)
    {
        var access = await guard.RolesAsync(cancellationToken);
        var rows = await db.Roles
            .Select(r => new
            {
                Name = r.Name!,
                r.Version,
                People = db.UserRoles.Count(ur => ur.RoleId == r.Id
                    && db.Users.Any(u => u.Id == ur.UserId && u.IsActive && u.OrganizationId == caller.OrganizationId)),
                IsOwn = db.UserRoles.Any(ur => ur.RoleId == r.Id && ur.UserId == caller.UserId),
            })
            .ToDictionaryAsync(r => r.Name, cancellationToken);

        return [.. RoleRules.Names.Where(rows.ContainsKey).Select(name =>
        {
            var (row, theirs) = (rows[name], access[name]);
            var isCovered = caller.Access.Covers(theirs);

            return new RoleItem(
                name,
                theirs.Reach,
                [.. Permissions.All.Where(theirs.May)],
                RoleRules.AllowedFor(name),
                row.People,
                row.Version,
                isCovered,
                isCovered && !row.IsOwn && name != Roles.SuperAdmin && caller.Access.May(Permissions.SettingsManage));
        })];
    }
}
