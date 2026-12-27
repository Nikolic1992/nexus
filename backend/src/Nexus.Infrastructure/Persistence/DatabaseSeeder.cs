using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Sla;

namespace Nexus.Infrastructure.Persistence;

/// <summary>
/// Inserts the default organisation with its departments, teams and categories, its SLA policies, the roles,
/// and any configured accounts. Demonstration data comes only with the demonstration accounts.
/// Safe to run repeatedly: existing rows are left as they are.
/// </summary>
public sealed class DatabaseSeeder(
    NexusDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    DemoDataSeeder demoData,
    ReferenceDataReader referenceData,
    SlaTracker sla,
    TimeProvider timeProvider,
    IOptions<SeedOptions> options)
{
    public const string OrganizationSlug = "nexus-demo";

    internal const string EscalationTeam = "IT Escalation";

    private static readonly DefaultDepartment[] Departments =
    [
        new("IT", "IT Support", "Devices, access, software and infrastructure.",
            ["Service Desk", "Infrastructure"],
            ["Access and accounts", "Hardware", "Network and VPN", "Software"]),
        new("HR", "Human Resources", "Onboarding, leave, contracts and employee relations.",
            ["People Operations", "Recruiting"],
            ["Contracts", "Leave", "Onboarding"]),
        new("FIN", "Finance", "Invoices, expenses, payroll and procurement.",
            ["Accounts Payable", "Payroll"],
            ["Expenses", "Invoices", "Payroll", "Procurement"]),
        new("OPS", "Operations", "Facilities, logistics and business continuity.",
            ["Facilities", "Logistics"],
            ["Facilities", "Logistics", "Supplies"]),
        new("CS", "Customer Support", "Questions and issues raised by external customers.",
            ["Customer Care"],
            ["Account question", "Complaint", "Order issue"]),
    ];

    // ".example" is reserved, so these addresses can never belong to anyone.
    private static readonly (string Email, string Name, string Role)[] DemoUsers =
    [
        ("superadmin@nexus.example", "Sofia Lindqvist", Roles.SuperAdmin),
        ("admin@nexus.example", "Daniel Okafor", Roles.Admin),
        ("manager@nexus.example", "Marta Kowalska", Roles.Manager),
        ("agent@nexus.example", "Ravi Menon", Roles.Agent),
        ("requester@nexus.example", "Elena Petrova", Roles.Requester),
        ("tomas.novak@nexus.example", "Tomas Novak", Roles.Agent),
        ("ingrid.solberg@nexus.example", "Ingrid Solberg", Roles.Agent),
        ("leila.haddad@nexus.example", "Leila Haddad", Roles.Agent),
        ("jonas.weber@nexus.example", "Jonas Weber", Roles.Agent),
        ("priya.nair@nexus.example", "Priya Nair", Roles.Agent),
        ("marcus.reid@nexus.example", "Marcus Reid", Roles.Requester),
        ("hannah.fischer@nexus.example", "Hannah Fischer", Roles.Requester),
        ("owen.clarke@nexus.example", "Owen Clarke", Roles.Requester),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var organizationId = await SeedOrganizationAsync(cancellationToken);
        var escalationTeam = await SeedSlaAsync(organizationId, cancellationToken);
        await SeedRolesAsync(cancellationToken);

        if (options.Value is { AdminEmail: { Length: > 0 } email, AdminPassword: { Length: > 0 } adminPassword })
        {
            await SeedUserAsync(organizationId, email, "Administrator", Roles.SuperAdmin, adminPassword);
        }

        if (options.Value.DemoPassword is { Length: > 0 } demoPassword)
        {
            var people = new Dictionary<string, Guid>();

            foreach (var (address, name, role) in DemoUsers)
            {
                people[address.Split('@')[0]] = await SeedUserAsync(organizationId, address, name, role, demoPassword);
            }

            await demoData.SeedAsync(organizationId, people, cancellationToken);

            // Where the demonstration data is older than the team, somebody still has to belong to it.
            if (escalationTeam is { } teamId
                && !await dbContext.TeamMembers.AnyAsync(m => m.TeamId == teamId, cancellationToken))
            {
                dbContext.TeamMembers.AddRange(
                    TeamMember.Create(teamId, people["manager"]), TeamMember.Create(teamId, people["tomas.novak"]));
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        // A running API would otherwise offer the old choices for up to ten minutes.
        await referenceData.ForgetAsync(organizationId, cancellationToken);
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

        await SeedDepartmentsAsync(organization.Id, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return organization.Id;
    }

    /// <summary>
    /// A department that already has teams or categories keeps exactly those, so nothing an administrator
    /// renamed or removed comes back.
    /// </summary>
    private async Task SeedDepartmentsAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var existing = await dbContext.Departments
            .Where(d => d.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);

        foreach (var defaults in Departments)
        {
            var department = existing.Find(d => d.Key == defaults.Key);

            if (department is null)
            {
                department = Department.Create(organizationId, defaults.Key, defaults.Name, defaults.Description);
                dbContext.Departments.Add(department);
            }

            if (!await dbContext.Teams.AnyAsync(t => t.DepartmentId == department.Id, cancellationToken))
            {
                dbContext.Teams.AddRange(defaults.Teams.Select(name => Team.Create(department.Id, name)));
            }

            if (!await dbContext.TicketCategories.AnyAsync(c => c.DepartmentId == department.Id, cancellationToken))
            {
                dbContext.TicketCategories.AddRange(
                    defaults.Categories.Select(name => TicketCategory.Create(department.Id, name)));
            }
        }
    }

    /// <summary>
    /// Office hours, a policy for everyone and one for IT, and the rule that hands critical IT tickets to a
    /// team of their own. Only while the organisation has no business hours, so nothing that was changed or
    /// deleted comes back. Open tickets are measured from this moment on.
    /// </summary>
    /// <returns>The team for escalations when it was created just now.</returns>
    private Task<Guid?> SeedSlaAsync(Guid organizationId, CancellationToken cancellationToken) =>
        dbContext.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await dbContext.BusinessHours.AnyAsync(h => h.OrganizationId == organizationId, ct))
                {
                    return null;
                }

                return await sla.ChangeRulesAsync(
                    organizationId, timeProvider.GetUtcNow(), () => AddSlaAsync(organizationId, ct), ct);
            },
            cancellationToken);

    private async Task<Guid?> AddSlaAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        DayOfWeek[] weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        var hours = BusinessHours.Create(
            organizationId, "Office hours", [.. weekdays.Select(day => new WorkingPeriod(day, new(8, 0), new(17, 0)))]);
        dbContext.BusinessHours.Add(hours);
        dbContext.SlaPolicies.Add(SlaPolicy.Create(organizationId, new SlaPolicyTerms(
            "Standard", null, hours.Id, 80,
            [
                new(TicketPriority.Critical, 60, 540),
                new(TicketPriority.High, 240, 1_080),
                new(TicketPriority.Medium, 540, 2_700),
                new(TicketPriority.Low, 1_080, 5_400),
            ],
            [])));

        var it = await dbContext.Departments
            .Where(d => d.OrganizationId == organizationId && d.Key == "IT" && d.IsActive)
            .Select(d => (Guid?)d.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (it is null || await dbContext.Teams.AnyAsync(t => t.DepartmentId == it && t.Name == EscalationTeam, cancellationToken))
        {
            return null;
        }

        var team = Team.Create(it.Value, EscalationTeam);
        dbContext.Teams.Add(team);
        dbContext.SlaPolicies.Add(SlaPolicy.Create(organizationId, new SlaPolicyTerms(
            "IT Support", it, hours.Id, 80,
            [
                new(TicketPriority.Critical, 30, 240),
                new(TicketPriority.High, 120, 540),
                new(TicketPriority.Medium, 480, 1_620),
                new(TicketPriority.Low, 960, 2_700),
            ],
            [new(SlaKind.Resolution, EscalationTrigger.Breached, team.Id, null)])));
        dbContext.WorkflowRules.Add(WorkflowRule.Create(organizationId, new WorkflowRuleTerms(
            "Critical IT tickets", IsActive: true, Position: 10, it, null, [TicketPriority.Critical], team.Id, null, null)));
        return team.Id;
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

    private async Task<Guid> SeedUserAsync(Guid organizationId, string email, string name, string role, string password)
    {
        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = ApplicationUser.Create(organizationId, email, name);
            Ensure(await userManager.CreateAsync(user, password), $"create {email}");
            Ensure(await userManager.AddToRoleAsync(user, role), $"give {email} the {role} role");
        }

        return user.Id;
    }

    private static void Ensure(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {action}: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }
    }

    private sealed record DefaultDepartment(string Key, string Name, string Description, string[] Teams, string[] Categories);
}
