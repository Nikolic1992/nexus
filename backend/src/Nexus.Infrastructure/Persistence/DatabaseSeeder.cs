using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;

namespace Nexus.Infrastructure.Persistence;

/// <summary>
/// Inserts the default organisation, departments, roles and any configured accounts.
/// Safe to run repeatedly: existing rows are left as they are.
/// </summary>
public sealed class DatabaseSeeder(
    NexusDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    IOptions<SeedOptions> options)
{
    public const string OrganizationSlug = "nexus-demo";

    private static readonly (string Key, string Name, string Description)[] Departments =
    [
        ("IT", "IT Support", "Devices, access, software and infrastructure."),
        ("HR", "Human Resources", "Onboarding, leave, contracts and employee relations."),
        ("FIN", "Finance", "Invoices, expenses, payroll and procurement."),
        ("OPS", "Operations", "Facilities, logistics and business continuity."),
        ("CS", "Customer Support", "Questions and issues raised by external customers."),
    ];

    // ".example" is reserved, so these addresses can never belong to anyone.
    private static readonly (string Email, string Name, string Role)[] DemoUsers =
    [
        ("superadmin@nexus.example", "Sofia Lindqvist", Roles.SuperAdmin),
        ("admin@nexus.example", "Daniel Okafor", Roles.Admin),
        ("manager@nexus.example", "Marta Kowalska", Roles.Manager),
        ("agent@nexus.example", "Ravi Menon", Roles.Agent),
        ("requester@nexus.example", "Elena Petrova", Roles.Requester),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var organizationId = await SeedOrganizationAsync(cancellationToken);
        await SeedRolesAsync(cancellationToken);

        if (options.Value is { AdminEmail: { Length: > 0 } email, AdminPassword: { Length: > 0 } adminPassword })
        {
            await SeedUserAsync(organizationId, email, "Administrator", Roles.SuperAdmin, adminPassword);
        }

        if (options.Value.DemoPassword is { Length: > 0 } demoPassword)
        {
            foreach (var (address, name, role) in DemoUsers)
            {
                await SeedUserAsync(organizationId, address, name, role, demoPassword);
            }
        }
    }

    private async Task<Guid> SeedOrganizationAsync(CancellationToken cancellationToken)
    {
        var organization = await dbContext.Organizations
            .SingleOrDefaultAsync(o => o.Slug == OrganizationSlug, cancellationToken);

        if (organization is null)
        {
            organization = Organization.Create("NEXUS Demo", OrganizationSlug, "Europe/Belgrade");
            dbContext.Organizations.Add(organization);
        }

        var existingKeys = await dbContext.Departments
            .Where(d => d.OrganizationId == organization.Id)
            .Select(d => d.Key)
            .ToListAsync(cancellationToken);

        foreach (var (key, name, description) in Departments.Where(d => !existingKeys.Contains(d.Key)))
        {
            dbContext.Departments.Add(Department.Create(organization.Id, key, name, description));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return organization.Id;
    }

    private async Task SeedRolesAsync(CancellationToken cancellationToken)
    {
        foreach (var (name, defaults) in Roles.DefaultPermissions)
        {
            var role = await roleManager.FindByNameAsync(name);
            var isNew = role is null;

            if (role is null)
            {
                role = ApplicationRole.Create(name);
                Ensure(await roleManager.CreateAsync(role), $"create role {name}");
            }

            // An administrator may have changed what a role can do, so later runs do not restore defaults.
            // SuperAdmin is the exception: it always receives permissions added by a new version.
            if (!isNew && name != Roles.SuperAdmin)
            {
                continue;
            }

            var held = await dbContext.RolePermissions
                .Where(rp => rp.RoleId == role.Id)
                .Select(rp => rp.Permission)
                .ToListAsync(cancellationToken);

            dbContext.RolePermissions.AddRange(defaults.Except(held).Select(p => RolePermission.Create(role.Id, p)));
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SeedUserAsync(Guid organizationId, string email, string name, string role, string password)
    {
        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = ApplicationUser.Create(organizationId, email, name);
            Ensure(await userManager.CreateAsync(user, password), $"create {email}");
            Ensure(await userManager.AddToRoleAsync(user, role), $"give {email} the {role} role");
        }
    }

    private static void Ensure(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {action}: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }
    }
}
