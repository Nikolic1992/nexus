using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Administration;

/// <summary>Nobody gives themselves or others more than they have.</summary>
public sealed class PrivilegeTests(NexusApiFactory factory)
{
    private static readonly string[] Everybody = [Roles.SuperAdmin, Roles.Admin, Roles.Manager, Roles.Agent, Roles.Requester];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string> AllRoles => [.. Everybody];

    /// <summary>
    /// Every role tries to change a person of every role into every role. Only the two administrative roles
    /// ever succeed, and an Admin never where a SuperAdmin is involved.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllRoles))]
    public async Task Each_role_can_change_only_people_and_grant_only_roles_that_do_not_exceed_it(string caller)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        // So that being the last one is never the reason for a refusal.
        await world.AddAsync(Roles.SuperAdmin);
        await world.AddAsync(Roles.SuperAdmin);
        var person = await world.AddAsync(caller, world.Desk);

        foreach (var from in Everybody)
        {
            foreach (var to in Everybody)
            {
                var target = await world.AddAsync(from);
                var expected = caller switch
                {
                    Roles.SuperAdmin => HttpStatusCode.OK,
                    Roles.Admin when from != Roles.SuperAdmin && to != Roles.SuperAdmin => HttpStatusCode.OK,
                    _ => HttpStatusCode.Forbidden,
                };

                var actual = await person.TryChangeUserAsync(target.Id, to);

                Assert.True(expected == actual, $"{caller} changes {from} to {to}: {actual}");
                Assert.Equal(expected == HttpStatusCode.OK ? to : from, await RoleOfAsync(target));
            }

            var victim = await world.AddAsync(from);
            var deactivates = caller == Roles.SuperAdmin || (caller == Roles.Admin && from != Roles.SuperAdmin);
            Assert.Equal(
                deactivates ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
                await person.TryChangeUserAsync(victim.Id, from, isActive: false));
            Assert.Equal(!deactivates, await IsActiveAsync(victim));
        }
    }

    [Theory]
    [MemberData(nameof(AllRoles))]
    public async Task Nobody_changes_their_own_access(string role)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        await world.AddAsync(Roles.SuperAdmin);
        var person = await world.AddAsync(role, world.Desk);

        foreach (var to in Everybody)
        {
            Assert.Equal(HttpStatusCode.Forbidden, await person.TryChangeUserAsync(person.Id, to));
        }

        Assert.Equal(HttpStatusCode.Forbidden, await person.TryChangeUserAsync(person.Id, role, isActive: false));
        Assert.Equal(role, await RoleOfAsync(person));
        Assert.True(await IsActiveAsync(person));
    }

    [Theory]
    [InlineData(Roles.Requester)]
    [InlineData(Roles.Agent)]
    [InlineData(Roles.Manager)]
    public async Task People_without_the_permission_reach_no_administrative_endpoint(string role)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(role, world.Desk);
        var other = await world.AddAsync(Roles.Requester);

        (HttpMethod Method, string Path, object? Body)[] requests =
        [
            (HttpMethod.Get, "/api/v1/users", null),
            (HttpMethod.Get, $"/api/v1/users/{other.Id}", null),
            (HttpMethod.Get, $"/api/v1/users/{other.Id}/impact", null),
            (HttpMethod.Get, "/api/v1/roles", null),
            (HttpMethod.Put, "/api/v1/roles/Agent", new { permissions = Permissions.All, version = 1 }),
            (HttpMethod.Post, "/api/v1/departments", new { key = "NEW", name = "New" }),
            (HttpMethod.Put, $"/api/v1/departments/{world.It.Id}", new { name = "Mine", isActive = true, version = 1 }),
            (HttpMethod.Get, $"/api/v1/departments/{world.It.Id}/impact", null),
            (HttpMethod.Post, "/api/v1/teams", new { departmentId = world.Hr.Id, name = "Mine" }),
            (HttpMethod.Put, $"/api/v1/teams/{world.Desk.Id}", new { name = "Mine", isActive = true, version = 1 }),
            (HttpMethod.Get, $"/api/v1/teams/{world.Desk.Id}/impact", null),
            // The way into another department's tickets.
            (HttpMethod.Put, $"/api/v1/teams/{world.People.Id}/members/{person.Id}", null),
            (HttpMethod.Delete, $"/api/v1/teams/{world.Desk.Id}/members/{person.Id}", null),
            (HttpMethod.Get, "/api/v1/categories/overview", null),
            (HttpMethod.Post, "/api/v1/categories", new { departmentId = world.It.Id, name = "Mine" }),
            (HttpMethod.Put, $"/api/v1/categories/{world.Hardware.Id}", new { name = "Mine", isActive = true, version = 1 }),
            (HttpMethod.Get, "/api/v1/admin/settings", null),
            (HttpMethod.Put, "/api/v1/admin/settings", new { timeZone = "UTC", version = 1 }),
        ];

        foreach (var (method, path, body) in requests)
        {
            await person.Browser.RefusedAsync(HttpStatusCode.Forbidden, method, path, body);
        }

        Assert.Equal(world.Desk.Name, (await world.Host.WithDbAsync(db => db.Teams.SingleAsync(t => t.Id == world.Desk.Id, Cancellation))).Name);
    }

    /// <summary>Everything stays inside the organisation, whatever the role.</summary>
    [Fact]
    public async Task Another_organisation_does_not_exist()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var other = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        var stranger = await other.AddAsync(Roles.Agent, other.Desk);

        (HttpMethod Method, string Path, object? Body)[] requests =
        [
            (HttpMethod.Get, $"/api/v1/users/{stranger.Id}", null),
            (HttpMethod.Get, $"/api/v1/users/{stranger.Id}/impact", null),
            (HttpMethod.Put, $"/api/v1/users/{stranger.Id}", new { role = Roles.Requester, isActive = false, version = 1 }),
            (HttpMethod.Get, $"/api/v1/departments/{other.It.Id}", null),
            (HttpMethod.Get, $"/api/v1/departments/{other.It.Id}/impact", null),
            (HttpMethod.Put, $"/api/v1/departments/{other.It.Id}", new { name = "Taken", isActive = false, version = 1 }),
            (HttpMethod.Get, $"/api/v1/teams/{other.Desk.Id}", null),
            (HttpMethod.Get, $"/api/v1/teams/{other.Desk.Id}/members", null),
            (HttpMethod.Get, $"/api/v1/teams/{other.Desk.Id}/impact", null),
            (HttpMethod.Put, $"/api/v1/teams/{other.Desk.Id}", new { name = "Taken", isActive = false, version = 1 }),
            (HttpMethod.Put, $"/api/v1/teams/{other.Desk.Id}/members/{admin.Id}", null),
            (HttpMethod.Put, $"/api/v1/teams/{world.Desk.Id}/members/{stranger.Id}", null),
            (HttpMethod.Delete, $"/api/v1/teams/{other.Desk.Id}/members/{stranger.Id}", null),
            (HttpMethod.Get, $"/api/v1/teams/{other.Desk.Id}/members/{stranger.Id}/impact", null),
            (HttpMethod.Get, $"/api/v1/categories/{other.Hardware.Id}", null),
            (HttpMethod.Get, $"/api/v1/categories/{other.Hardware.Id}/impact", null),
            (HttpMethod.Put, $"/api/v1/categories/{other.Hardware.Id}", new { name = "Taken", isActive = false, version = 1 }),
        ];

        foreach (var (method, path, body) in requests)
        {
            await admin.Browser.RefusedAsync(HttpStatusCode.NotFound, method, path, body);
        }

        // Not by the back door of a new record either.
        await admin.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/teams", new { departmentId = other.It.Id, name = "Ours" });
        await admin.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/categories", new { departmentId = other.It.Id, name = "Ours" });
        var users = await admin.Browser.GetAsync<Application.Common.PagedResult<UserItem>>("/api/v1/users?pageSize=100");
        Assert.Equal([admin.Id], users.Items.Select(u => u.Id));
        Assert.True(await IsActiveAsync(stranger));
    }

    /// <summary>
    /// Two SuperAdmins remove each other at the same moment. Whoever comes second is no SuperAdmin any more
    /// by the time it is their turn, so one always remains.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_super_admin_remains_when_two_act_at_once(bool deactivates)
    {
        await using var second = factory.WithWebHostBuilder(_ => { });

        for (var round = 0; round < 5; round++)
        {
            using var world = await TicketWorld.CreateAsync(factory);
            var one = await world.AddAsync(Roles.SuperAdmin);
            var two = await world.AddAsync(Roles.SuperAdmin);
            using var elsewhere = two.On(second);
            var other = two with { Browser = elsewhere };
            var role = deactivates ? Roles.SuperAdmin : Roles.Requester;

            var results = await Task.WhenAll(
                Task.Run(() => one.TryChangeUserAsync(two.Id, role, !deactivates), Cancellation),
                Task.Run(() => other.TryChangeUserAsync(one.Id, role, !deactivates), Cancellation));

            Assert.Single(results, HttpStatusCode.OK);
            Assert.Single(results, status => status is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);
            Assert.Equal(1, await SuperAdminsAsync(world));
        }
    }

    /// <summary>The rule itself, which the locks and the refusals above should make unnecessary.</summary>
    [Fact]
    public async Task The_last_active_super_admin_is_recognised()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.SuperAdmin);
        var gone = await world.AddAsync(Roles.SuperAdmin);
        Assert.False((await admin.Browser.GetAsync<UserImpact>($"/api/v1/users/{gone.Id}/impact")).IsLastSuperAdmin);

        await admin.ChangeUserAsync(gone.Id, Roles.SuperAdmin, isActive: false);

        Assert.True((await admin.Browser.GetAsync<UserImpact>($"/api/v1/users/{admin.Id}/impact")).IsLastSuperAdmin);
        await Assert.ThrowsAsync<Domain.Exceptions.DomainException>(() => factory.WithDbAsync(db => db.ExecuteInTransactionAsync(
            async ct =>
            {
                await db.Users.Where(u => u.Id == admin.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false), ct);
                await new AccessGuard(db, null!).EnsureSuperAdminRemainsAsync(world.Organization.Id, ct);
                return true;
            },
            Cancellation)));
    }

    /// <summary>Whose right the filter in front of the endpoint has seen a minute ago does not have it now.</summary>
    [Fact]
    public async Task The_callers_access_is_read_again_and_not_taken_from_the_cache()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var person = await world.AddAsync(Roles.Requester);
        Assert.Equal(HttpStatusCode.OK, await admin.Browser.StatusOfAsync("/api/v1/users"));
        await factory.SetRoleAsync(admin.Id, Roles.Agent);

        Assert.Equal(HttpStatusCode.Forbidden, await admin.TryChangeUserAsync(person.Id, Roles.Admin));
        Assert.Equal(Roles.Requester, await RoleOfAsync(person));
    }

    /// <summary>
    /// <see cref="TicketVisibility.StaffOf"/> asks the same question as <see cref="TicketViewer.WorksIn"/>
    /// from the other side. They have to give the same answer for every role.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllRoles))]
    public async Task The_staff_of_a_department_are_those_who_work_in_it(string role)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var member = await world.AddAsync(role, world.Desk);
        var outsider = await world.AddAsync(role);

        foreach (var person in new[] { member, outsider })
        {
            foreach (var department in new[] { world.It, world.Hr })
            {
                await using var scope = factory.Services.CreateAsyncScope();
                var viewer = await scope.ServiceProvider.GetRequiredService<TicketViewerReader>().GetAsync(person.Id, Cancellation);
                var isStaff = await factory.WithDbAsync(db =>
                    db.StaffOf(world.Organization.Id, department.Id).AnyAsync(u => u.Id == person.Id, Cancellation));
                Assert.Equal(viewer.WorksIn(department.Id), isStaff);
            }
        }
    }

    private Task<int> SuperAdminsAsync(TicketWorld world) => factory.WithDbAsync(db => db.Users.CountAsync(
        u => u.OrganizationId == world.Organization.Id
            && u.IsActive
            && db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin)),
        Cancellation));

    private Task<string> RoleOfAsync(Person person) => factory.WithDbAsync(db => db.UserRoles
        .Where(ur => ur.UserId == person.Id)
        .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!)
        .SingleAsync(Cancellation));

    private Task<bool> IsActiveAsync(Person person) => factory.WithDbAsync(db =>
        db.Users.Where(u => u.Id == person.Id).Select(u => u.IsActive).SingleAsync(Cancellation));
}
