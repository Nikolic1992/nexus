using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Administration;

public sealed class UserTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task People_are_found_by_name_address_role_and_state()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk, world.People);
        var requester = await world.AddAsync(Roles.Requester);
        await admin.ChangeUserAsync(requester.Id, Roles.Requester, isActive: false);

        async Task<List<Guid>> FindAsync(string query) =>
            [.. (await admin.Browser.GetAsync<PagedResult<UserItem>>($"/api/v1/users?{query}")).Items.Select(u => u.Id)];

        Assert.Equal([admin.Id, agent.Id, requester.Id], await FindAsync("sort=createdAt"));
        Assert.Equal([requester.Id, agent.Id, admin.Id], await FindAsync("sort=-createdAt"));
        Assert.Equal([agent.Id], await FindAsync("role=Agent"));
        Assert.Equal([requester.Id], await FindAsync("isActive=false"));
        Assert.Equal([agent.Id], await FindAsync($"search={agent.Email[5..20].ToUpperInvariant()}"));
        Assert.Equal([agent.Id], await FindAsync("search=agent%202"));
        // A wildcard is only a character.
        Assert.Empty(await FindAsync("search=%25"));
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, "/api/v1/users?sort=passwordHash");
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, "/api/v1/users?role=Root");
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, "/api/v1/users?rol=Agent");

        var item = await admin.UserAsync(agent.Id);
        Assert.Equal([Roles.Agent], item.Roles);
        Assert.Equal(["Human Resources: People Operations", "IT Support: Service Desk"], item.Teams.Select(t => $"{t.Department}: {t.Name}"));
        Assert.True(item.MayChange);
        Assert.False((await admin.UserAsync(admin.Id)).MayChange);
    }

    /// <summary>At once, on every instance: the token, the refresh token and the password all stop working.</summary>
    [Fact]
    public async Task Deactivating_ends_every_session_on_every_instance()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await using var second = factory.WithWebHostBuilder(_ => { });
        using var elsewhere = agent.On(second);
        Assert.Equal(HttpStatusCode.OK, await elsewhere.StatusOfAsync("/api/v1/auth/me"));

        await admin.ChangeUserAsync(agent.Id, Roles.Agent, isActive: false);

        Assert.Equal(HttpStatusCode.Unauthorized, await agent.Browser.StatusOfAsync("/api/v1/tickets"));
        Assert.Equal(HttpStatusCode.Unauthorized, await elsewhere.StatusOfAsync("/api/v1/tickets"));
        Assert.Equal(HttpStatusCode.Unauthorized, await elsewhere.RefreshAsync());
        using var login = await agent.Browser.PostAsync(
            "/api/v1/auth/login", new { email = agent.Email, password = BrowserClient.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Equal(AuditActions.UserDeactivated, (await admin.LastAuditAsync(agent.Id)).Action);

        // Activated again, the old tokens stay dead, and signing in works.
        await admin.ChangeUserAsync(agent.Id, Roles.Agent);
        Assert.Equal(HttpStatusCode.Unauthorized, await elsewhere.StatusOfAsync("/api/v1/tickets"));
        await agent.Browser.LoginAsync(agent.Email);
        Assert.Equal(HttpStatusCode.OK, await agent.Browser.StatusOfAsync("/api/v1/tickets"));
    }

    [Fact]
    public async Task A_new_role_applies_to_the_next_request_on_every_instance()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var person = await world.AddAsync(Roles.Requester);
        await using var second = factory.WithWebHostBuilder(_ => { });
        using var elsewhere = person.On(second);
        Assert.Equal(HttpStatusCode.Forbidden, await elsewhere.StatusOfAsync("/api/v1/users"));

        await admin.ChangeUserAsync(person.Id, Roles.Admin);
        Assert.Equal(HttpStatusCode.OK, await elsewhere.StatusOfAsync("/api/v1/users"));

        await admin.ChangeUserAsync(person.Id, Roles.Agent);
        Assert.Equal(HttpStatusCode.Forbidden, await elsewhere.StatusOfAsync("/api/v1/users"));
        Assert.Equal(HttpStatusCode.OK, await elsewhere.StatusOfAsync("/api/v1/customers"));

        var entry = await admin.LastAuditAsync(person.Id);
        Assert.Equal((AuditActions.UserChanged, admin.Id), (entry.Action, entry.Actor!.Id));
        Assert.Equal([new("role", Roles.Admin, Roles.Agent)], entry.Changes);
    }

    [Fact]
    public async Task Open_tickets_go_back_to_the_team_as_announced()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var open = await admin.OpenForAsync(world.It, agent, world.Desk);
        var teamless = await admin.OpenForAsync(world.It, agent);
        var done = await admin.OpenForAsync(world.It, agent, world.Desk);
        await admin.Browser.SendAsync<object>(HttpMethod.Post, $"/api/v1/tickets/{done.Id}/status", new { version = done.Version, status = "Resolved" });
        await admin.AddRuleAsync("To the agent", new { departmentId = world.It.Id, teamId = world.Desk.Id, assigneeId = agent.Id });
        await admin.Browser.SendAsync<object>(HttpMethod.Post, "/api/v1/saved-views", new { name = "Theirs", filter = new { assignee = new[] { agent.Id } } });

        var impact = await admin.Browser.GetAsync<UserImpact>($"/api/v1/users/{agent.Id}/impact");
        await admin.ChangeUserAsync(agent.Id, Roles.Agent, isActive: false);

        Assert.Equal(new UserImpact(OpenTickets: 2, WorkflowRules: 1, SavedViews: 1, IsLastSuperAdmin: false), impact);
        var after = await admin.ReadAsync(open.Id);
        Assert.Equal((null, world.Desk.Id, open.Version + 1), (after.Assignee, after.Team?.Id, after.Version));
        Assert.Null((await admin.ReadAsync(teamless.Id)).Assignee);
        // Credit for finished work stays.
        Assert.Equal(agent.Id, (await admin.ReadAsync(done.Id)).Assignee?.Id);
        Assert.Contains((await admin.LastAuditAsync(agent.Id)).Changes, c => c == new Domain.Entities.AuditChange("ticketsReleased", null, "2"));
        Assert.Contains(await admin.HistoryAsync(open.Id), h => h.Changes.Contains(new("assignee", agent.Name, null)));

        // Opened again, a finished ticket does not go back to somebody who is gone.
        var resolved = await admin.ReadAsync(done.Id);
        await admin.Browser.SendAsync<object>(HttpMethod.Post, $"/api/v1/tickets/{done.Id}/status", new { version = resolved.Version, status = "Reopened" });
        Assert.Null((await admin.ReadAsync(done.Id)).Assignee);
    }

    [Fact]
    public async Task Somebody_who_becomes_a_requester_leaves_their_teams()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk, world.Network);
        var ticket = await admin.OpenForAsync(world.It, agent, world.Desk);
        Assert.Equal(HttpStatusCode.OK, await agent.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));

        var item = await admin.ChangeUserAsync(agent.Id, Roles.Requester);

        Assert.Empty(item.Teams);
        Assert.Null((await admin.ReadAsync(ticket.Id)).Assignee);
        Assert.Equal(HttpStatusCode.NotFound, await agent.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));
        Assert.Equal(
            ["IT Support: Network", "IT Support: Service Desk"],
            (await admin.LastAuditAsync(agent.Id)).Changes.Where(c => c.Field == "team").Select(c => c.From).Order());

        // Made an agent again, they start without the old access.
        await admin.ChangeUserAsync(agent.Id, Roles.Agent);
        Assert.Equal(HttpStatusCode.NotFound, await agent.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));
    }

    [Fact]
    public async Task The_second_of_two_administrators_is_told_that_they_are_late()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var one = await world.AddAsync(Roles.Admin);
        var two = await world.AddAsync(Roles.Admin);
        var person = await world.AddAsync(Roles.Requester);

        var results = await Task.WhenAll(
            Task.Run(() => one.TryChangeUserAsync(person.Id, Roles.Agent), Cancellation),
            Task.Run(() => two.TryChangeUserAsync(person.Id, Roles.Manager), Cancellation));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Order());
        Assert.Equal(2, (await one.UserAsync(person.Id)).Version);
    }

    /// <summary>Tickets given to somebody while they are being deactivated do not stay with them.</summary>
    [Fact]
    public async Task No_ticket_slips_through_to_somebody_who_is_being_deactivated()
    {
        for (var round = 0; round < 4; round++)
        {
            using var world = await TicketWorld.CreateAsync(factory);
            var admin = await world.AddAsync(Roles.Admin);
            var agent = await world.AddAsync(Roles.Agent, world.Desk);

            var opening = Enumerable.Range(0, 12).Select(_ => Task.Run(
                async () =>
                {
                    using var response = await admin.Browser.PostAsync("/api/v1/tickets", new
                    {
                        subject = "Now",
                        description = "x",
                        departmentId = world.It.Id,
                        teamId = world.Desk.Id,
                        assigneeId = agent.Id,
                    });
                    return response.StatusCode;
                },
                Cancellation)).ToList();
            await Task.Delay(round * 10, Cancellation);
            Assert.Equal(HttpStatusCode.OK, await admin.TryChangeUserAsync(agent.Id, Roles.Agent, isActive: false));

            Assert.All(await Task.WhenAll(opening), status => Assert.True(status is HttpStatusCode.Created or HttpStatusCode.BadRequest));
            Assert.Equal(0, await world.CountTicketsOfAsync(agent));
        }
    }

    [Fact]
    public async Task Nothing_an_administrator_sees_or_leaves_behind_contains_a_secret()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var person = await world.AddAsync(Roles.Requester);
        await admin.ChangeUserAsync(person.Id, Roles.Agent, isActive: false);
        var secrets = await factory.WithDbAsync(db => db.Users.Where(u => u.Id == person.Id)
            .Select(u => new[] { u.PasswordHash!, u.SecurityStamp! }).SingleAsync(Cancellation));

        foreach (var path in new[] { $"/api/v1/users/{person.Id}", "/api/v1/users", $"/api/v1/admin/audit-log?entityId={person.Id}" })
        {
            using var response = await admin.Browser.SendAsync(HttpMethod.Get, path);
            var text = await response.Content.ReadAsStringAsync(Cancellation);
            Assert.All(secrets, secret => Assert.DoesNotContain(secret, text, StringComparison.Ordinal));
            Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
