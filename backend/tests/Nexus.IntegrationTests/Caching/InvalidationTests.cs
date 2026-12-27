using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Caching;

/// <summary>Two instances behind one load balancer: what one of them changes, the other has to know.</summary>
public sealed class InvalidationTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reference_data_that_one_instance_changed_is_new_on_the_other_at_once()
    {
        await using var second = Second();
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(Roles.Requester);
        using var elsewhere = Elsewhere(second, person);
        // Both have it, and have had it twice.
        Assert.Equal(["Network", "People Operations", "Service Desk"], await TeamsAsync(person.Browser));
        await SettledAsync();
        Assert.Equal(["Network", "People Operations", "Service Desk"], await TeamsAsync(elsewhere));
        Assert.Equal(["Network", "People Operations", "Service Desk"], await TeamsAsync(elsewhere));
        await factory.WithDbAsync(db => db.Teams.Where(t => t.Id == world.Network.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.IsActive, false), Cancellation));
        // It really comes from the cache.
        Assert.Equal(3, (await TeamsAsync(elsewhere)).Count);

        await factory.Services.GetRequiredService<ReferenceDataReader>().ForgetAsync(world.Organization.Id, Cancellation);

        Assert.Equal(["People Operations", "Service Desk"], await TeamsAsync(elsewhere));
        Assert.Equal(["People Operations", "Service Desk"], await TeamsAsync(person.Browser));
    }

    [Fact]
    public async Task A_role_that_one_instance_took_away_is_gone_on_the_other_at_once()
    {
        await using var second = Second();
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        using var elsewhere = Elsewhere(second, admin);
        Assert.Equal(HttpStatusCode.OK, await admin.Browser.StatusOfAsync("/api/v1/sla/policies"));
        await SettledAsync();
        Assert.Equal(HttpStatusCode.OK, await elsewhere.StatusOfAsync("/api/v1/sla/policies"));

        await factory.SetRoleAsync(admin.Id, Roles.Requester);
        await factory.Services.GetRequiredService<IUserAccessReader>().GetFreshAsync(admin.Id, Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, await elsewhere.StatusOfAsync("/api/v1/sla/policies"));
        Assert.Equal(HttpStatusCode.Forbidden, await admin.Browser.StatusOfAsync("/api/v1/sla/policies"));
    }

    /// <summary>Which tickets somebody sees is not cached at all, so nothing has to be told to anybody.</summary>
    [Fact]
    public async Task Whoever_leaves_a_team_loses_its_tickets_everywhere_with_the_next_request()
    {
        await using var second = Second();
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        using var elsewhere = Elsewhere(second, agent);
        var ticket = await admin.OpenAsync(world.It);

        foreach (var browser in new[] { agent.Browser, elsewhere })
        {
            Assert.Equal(ticket.Id, (await browser.GetAsync<TicketDetail>($"/api/v1/tickets/{ticket.Id}")).Id);
            Assert.Equal(1, (await browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets")).TotalCount);
            Assert.Contains(ticket.Number, await TextAsync(browser, "/api/v1/dashboard/activity"), StringComparison.Ordinal);
        }

        await factory.WithDbAsync(db => db.TeamMembers.Where(m => m.UserId == agent.Id).ExecuteDeleteAsync(Cancellation));

        foreach (var browser in new[] { agent.Browser, elsewhere })
        {
            Assert.Equal(HttpStatusCode.NotFound, await browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}"));
            Assert.Equal(0, (await browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets")).TotalCount);
            Assert.DoesNotContain(ticket.Number, await TextAsync(browser, "/api/v1/dashboard/activity"), StringComparison.Ordinal);
            // Not even as a number, although reports are kept for a minute.
            Assert.Contains("\"open\":0", await TextAsync(browser, "/api/v1/dashboard/summary"), StringComparison.Ordinal);
        }
    }

    private WebApplicationFactory<Program> Second()
    {
        var host = factory.WithWebHostBuilder(_ => { });
        _ = host.Services;
        return host;
    }

    private static BrowserClient Elsewhere(WebApplicationFactory<Program> host, Person person) =>
        new(host) { AccessToken = person.Browser.AccessToken };

    private static async Task<List<string>> TeamsAsync(BrowserClient browser) =>
        (await browser.GetAsync<List<TeamItem>>("/api/v1/teams")).ConvertAll(t => t.Name);

    private static async Task<string> TextAsync(BrowserClient browser, string path)
    {
        using var response = await browser.SendAsync(HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Cancellation);
    }

    /// <summary>What a request found is written to Redis after its answer.</summary>
    private static Task SettledAsync() => Task.Delay(300, Cancellation);
}
