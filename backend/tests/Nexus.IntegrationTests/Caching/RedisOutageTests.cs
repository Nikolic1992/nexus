using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;
using StackExchange.Redis;

namespace Nexus.IntegrationTests.Caching;

/// <summary>Redis goes away while people are working, and comes back.</summary>
public sealed class RedisOutageTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Everything_keeps_working_while_redis_is_away(bool isSilent)
    {
        var options = ConfigurationOptions.Parse(NexusApiFactory.RedisConnectionString);
        var (address, port) = options.EndPoints[0] switch
        {
            DnsEndPoint dns => (dns.Host, dns.Port),
            IPEndPoint ip => (ip.Address.ToString(), ip.Port),
            _ => throw new InvalidOperationException("Unknown kind of address."),
        };
        await using var proxy = new TcpProxy(address, port);
        options.EndPoints.Clear();
        options.EndPoints.Add("127.0.0.1", proxy.Port);
        await using var host = factory.WithWebHostBuilder(b =>
            b.UseSetting("ConnectionStrings:Redis", options.ToString(includePassword: true)));
        _ = host.Services;
        using var world = await TicketWorld.CreateAsync(host);
        var admin = await world.AddAsync(Roles.Admin);
        await WorkAsync(world, admin);
        Assert.Equal("Healthy", await HealthAsync(host));

        if (isSilent)
        {
            proxy.Silence();
        }
        else
        {
            proxy.Cut();
        }

        // Not one request fails, from the very first on. That includes signing in and taking a role away.
        var clock = Stopwatch.StartNew();
        await WorkAsync(world, admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await WorkAsync(world, agent);
        Assert.Equal(HttpStatusCode.Forbidden, await agent.Browser.StatusOfAsync("/api/v1/sla/policies"));
        await host.SetRoleAsync(admin.Id, Roles.Requester);
        Assert.Equal(HttpStatusCode.Forbidden, await admin.Browser.StatusOfAsync("/api/v1/sla/policies"));
        // Withdrawing something from the cache comes after the change is saved, so it must not fail either.
        await host.Services.GetRequiredService<ReferenceDataReader>().ForgetAsync(world.Organization.Id, Cancellation);
        await host.Services.GetRequiredService<IUserAccessReader>().GetFreshAsync(agent.Id, Cancellation);
        Assert.Equal("Degraded", await HealthAsync(host));
        // Slower, but nobody waits for each piece of data until a time limit runs out.
        Assert.InRange(clock.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(20));

        proxy.Restore();
        await Sla.SlaWorld.EventuallyAsync(async () => await HealthAsync(host) == "Healthy", "Redis to be found again");
        await WorkAsync(world, agent);
    }

    private static async Task WorkAsync(TicketWorld world, Person person)
    {
        var ticket = await person.OpenAsync(world.It);
        await person.SayAsync(ticket.Id, "On my way.");
        await person.ReadAsync(ticket.Id);
        Assert.NotEmpty((await person.Browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets")).Items);

        foreach (var path in new[] { "/api/v1/departments", "/api/v1/teams", "/api/v1/queues", "/api/v1/dashboard/summary", "/api/v1/dashboard/trends" })
        {
            Assert.Equal(HttpStatusCode.OK, await person.Browser.StatusOfAsync(path));
        }
    }

    private static async Task<string> HealthAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host)
    {
        using var browser = new BrowserClient(host);
        using var response = await browser.SendAsync(HttpMethod.Get, "/health/ready");
        // Degraded still answers 200, so that the instance keeps getting requests.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Cancellation);
    }
}
