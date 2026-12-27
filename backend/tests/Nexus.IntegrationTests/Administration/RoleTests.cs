using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Administration;

/// <summary>
/// What a role may do is shared by everybody in the database, so these tests have one of their own. Each puts
/// back what it changed.
/// </summary>
public sealed class RoleTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string[] Default(string role) => [.. Roles.DefaultPermissions[role]];

    [Fact]
    public async Task A_changed_permission_applies_to_everybody_with_the_role_on_every_instance_at_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        var agents = new[] { await world.AddAsync(Roles.Agent, world.Desk), await world.AddAsync(Roles.Agent), await world.AddAsync(Roles.Agent) };
        await using var second = factory.WithWebHostBuilder(_ => { });
        var elsewhere = agents.Select(a => a.On(second)).ToList();

        async Task<HttpStatusCode[]> StatusesAsync() => await Task.WhenAll(
            agents.Select(a => a.Browser).Concat(elsewhere).Select(b => b.StatusOfAsync("/api/v1/reports/agents")));

        Assert.All(await StatusesAsync(), status => Assert.Equal(HttpStatusCode.Forbidden, status));

        var role = await admin.ChangeRoleAsync(Roles.Agent, [.. Default(Roles.Agent), Permissions.ReportsRead]);
        Assert.All(await StatusesAsync(), status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Contains(Permissions.ReportsRead, role.Permissions);
        var entry = await admin.LastAuditAsync(await RoleIdAsync(Roles.Agent));
        Assert.Equal(AuditActions.RoleChanged, entry.Action);
        Assert.Equal([new AuditChange("permission", null, Permissions.ReportsRead)], entry.Changes);

        await admin.ChangeRoleAsync(Roles.Agent, Default(Roles.Agent));
        Assert.All(await StatusesAsync(), status => Assert.Equal(HttpStatusCode.Forbidden, status));
        elsewhere.ForEach(b => b.Dispose());
    }

    [Fact]
    public async Task An_admin_reads_the_roles_and_changes_none()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        var roles = await admin.Browser.GetAsync<List<RoleItem>>("/api/v1/roles");

        Assert.Equal([Roles.SuperAdmin, Roles.Admin, Roles.Manager, Roles.Agent, Roles.Requester], roles.Select(r => r.Name));
        Assert.All(roles, r => Assert.False(r.MayChange));
        Assert.Equal([false, true, true, true, true], roles.Select(r => r.MayGrant));
        await admin.Browser.RefusedAsync(
            HttpStatusCode.Forbidden, HttpMethod.Put, "/api/v1/roles/Agent", new { permissions = Permissions.All, version = 1 });
    }

    /// <summary>
    /// With the permission to change roles, an Admin could otherwise give the missing rights to a role and the
    /// role to an accomplice, or to themselves.
    /// </summary>
    [Fact]
    public async Task An_admin_who_may_change_roles_gives_only_what_they_have()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var super = await world.AddAsync(Roles.SuperAdmin);
        var admin = await world.AddAsync(Roles.Admin);
        string[] permissions = [.. Permissions.All.Except([Permissions.TicketsDelete])];
        await super.ChangeRoleAsync(Roles.Admin, permissions);

        try
        {
            await admin.ChangeRoleAsync(Roles.Manager, [.. Default(Roles.Manager), Permissions.SlaManage]);

            // Not what they lack, not their own role, not the one above them.
            var version = (await admin.RoleAsync(Roles.Manager)).Version;
            await admin.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/v1/roles/Manager",
                new { permissions = Default(Roles.Manager).Append(Permissions.TicketsDelete), version });
            version = (await admin.RoleAsync(Roles.Admin)).Version;
            await admin.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/v1/roles/Admin", new { permissions = Permissions.All, version });
            await admin.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/v1/roles/Admin", new { permissions, version });
            await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Put, "/api/v1/roles/SuperAdmin", new { permissions, version = 1 });

            // A role that has more than they have is out of reach as a whole, and so are the people with it.
            await super.ChangeRoleAsync(Roles.Manager, [.. Default(Roles.Manager), Permissions.TicketsDelete]);
            var manager = await world.AddAsync(Roles.Manager);
            var requester = await world.AddAsync(Roles.Requester);
            Assert.Equal((false, false), ((await admin.RoleAsync(Roles.Manager)).MayChange, (await admin.RoleAsync(Roles.Manager)).MayGrant));
            Assert.Equal(HttpStatusCode.Forbidden, await admin.TryChangeUserAsync(manager.Id, Roles.Requester));
            Assert.Equal(HttpStatusCode.Forbidden, await admin.TryChangeUserAsync(manager.Id, Roles.Manager, isActive: false));
            Assert.Equal(HttpStatusCode.Forbidden, await admin.TryChangeUserAsync(requester.Id, Roles.Manager));
            await admin.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"/api/v1/teams/{world.Desk.Id}/members/{manager.Id}");
        }
        finally
        {
            await super.ChangeRoleAsync(Roles.Manager, Default(Roles.Manager));
            await super.ChangeRoleAsync(Roles.Admin, Default(Roles.Admin));
        }
    }

    [Theory]
    [InlineData(Roles.Requester, Permissions.TicketsUpdate)]
    [InlineData(Roles.Requester, Permissions.ReportsRead)]
    [InlineData(Roles.Requester, Permissions.KnowledgeManage)]
    [InlineData(Roles.Agent, Permissions.UsersManage)]
    [InlineData(Roles.Manager, Permissions.DepartmentsManage)]
    [InlineData(Roles.Manager, Permissions.SettingsManage)]
    [InlineData(Roles.Agent, Permissions.AuditRead)]
    public async Task Some_permissions_do_not_suit_a_role_whoever_gives_them(string role, string permission)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);

        var problem = await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Put, $"/api/v1/roles/{role}",
            new { permissions = Default(role).Append(permission), version = (await admin.RoleAsync(role)).Version });

        Assert.Contains(permission, problem.GetProperty("errors").GetProperty("permissions")[0].GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Somebody can have put more into the table. It gives nothing away, because these permissions need a role
    /// that sees the whole organisation as well.
    /// </summary>
    [Fact]
    public async Task A_permission_without_the_reach_opens_nothing()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var id = await RoleIdAsync(Roles.Manager);
        string[] odd = [Permissions.UsersManage, Permissions.DepartmentsManage, Permissions.SettingsManage];
        await factory.WithDbAsync(db =>
        {
            db.RolePermissions.AddRange(odd.Select(p => RolePermission.Create(id, p)));
            return db.SaveChangesAsync(Cancellation);
        });

        try
        {
            var manager = await world.AddAsync(Roles.Manager, world.Desk);
            var person = await world.AddAsync(Roles.Requester);

            foreach (var path in new[] { "/api/v1/users", "/api/v1/roles", "/api/v1/categories/overview", "/api/v1/admin/settings" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, await manager.Browser.StatusOfAsync(path));
            }

            Assert.Equal(HttpStatusCode.Forbidden, await manager.TryChangeUserAsync(person.Id, Roles.Agent));
            await manager.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"/api/v1/teams/{world.People.Id}/members/{manager.Id}");
            await manager.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/v1/roles/Agent", new { permissions = odd, version = 1 });
        }
        finally
        {
            await factory.WithDbAsync(db => db.RolePermissions
                .Where(p => p.RoleId == id && odd.Contains(p.Permission)).ExecuteDeleteAsync(Cancellation));
        }
    }

    [Fact]
    public async Task What_an_administrator_changed_survives_another_seed()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        await admin.ChangeRoleAsync(Roles.Manager, Permissions.TicketsRead);

        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(Cancellation);

            Assert.Equal([Permissions.TicketsRead], (await admin.RoleAsync(Roles.Manager)).Permissions);
        }
        finally
        {
            await admin.ChangeRoleAsync(Roles.Manager, Default(Roles.Manager));
        }
    }

    [Fact]
    public async Task Two_changes_to_one_role_do_not_overwrite_each_other()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var one = await world.AddAsync(Roles.SuperAdmin);
        var two = await world.AddAsync(Roles.SuperAdmin);
        var version = (await one.RoleAsync(Roles.Requester)).Version;

        var results = await Task.WhenAll(new[] { one, two }.Select(admin => Task.Run(
            async () =>
            {
                using var response = await admin.Browser.SendAsync(
                    HttpMethod.Put, "/api/v1/roles/Requester", new { permissions = Default(Roles.Requester), version });
                return response.StatusCode;
            },
            Cancellation)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Order());
        await one.Browser.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Put, "/api/v1/roles/Root", new { permissions = Array.Empty<string>(), version });
        await one.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Put, "/api/v1/roles/Agent", new { permissions = new[] { "root" }, version });
    }

    private Task<Guid> RoleIdAsync(string name) => factory.WithDbAsync(db =>
        db.Roles.Where(r => r.Name == name).Select(r => r.Id).SingleAsync(Cancellation));
}
