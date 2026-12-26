using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class DirectoryTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Everyone_can_read_the_choices_of_their_own_organisation()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);

        var departments = await requester.Browser.GetAsync<List<DepartmentChoice>>("/api/v1/departments");
        var teams = await requester.Browser.GetAsync<List<TeamItem>>("/api/v1/teams");
        var itTeams = await requester.Browser.GetAsync<List<TeamItem>>($"/api/v1/teams?departmentId={world.It.Id}");
        var categories = await requester.Browser.GetAsync<List<CategoryItem>>($"/api/v1/categories?departmentId={world.Hr.Id}");

        Assert.Equal([world.Hr.Id, world.It.Id], departments.Select(d => d.Id));
        Assert.DoesNotContain(departments, d => d.WorksHere);
        Assert.Equal([world.It.Id], (await agent.Browser.GetAsync<List<DepartmentChoice>>("/api/v1/departments"))
            .Where(d => d.WorksHere).Select(d => d.Id));
        Assert.Equal(3, teams.Count);
        Assert.Equal(["Network", "Service Desk"], itTeams.Select(t => t.Name));
        Assert.Equal([world.Leave.Id], categories.Select(c => c.Id));
    }

    [Fact]
    public async Task Assignees_are_active_agents_of_the_team_or_department()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var manager = await world.AddAsync(Roles.Manager, world.Network, world.Desk);
        var hrAgent = await world.AddAsync(Roles.Agent, world.People);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester, world.Desk);
        var gone = await world.AddAsync(Roles.Agent, world.Desk);
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == gone.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.IsActive, false), Cancellation));

        Assert.Equal([agent.Id, manager.Id], await AssigneesAsync(agent, $"?teamId={world.Desk.Id}"));
        Assert.Equal([manager.Id], await AssigneesAsync(agent, $"?teamId={world.Network.Id}"));
        Assert.Equal([hrAgent.Id], await AssigneesAsync(agent, $"?departmentId={world.Hr.Id}"));
        Assert.Equal([agent.Id, manager.Id], await AssigneesAsync(agent, ""));
        Assert.Equal([agent.Id, hrAgent.Id, manager.Id], await AssigneesAsync(admin, ""));
        Assert.Equal(HttpStatusCode.Forbidden, await requester.Browser.StatusOfAsync("/api/v1/assignees"));
    }

    [Fact]
    public async Task People_are_found_by_name_or_address_within_the_organisation()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var elsewhere = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);
        await elsewhere.AddAsync(Roles.Requester);

        var byName = await agent.Browser.GetAsync<List<RequesterReference>>("/api/v1/requesters?search=requester");
        var byEmail = await agent.Browser.GetAsync<List<RequesterReference>>($"/api/v1/requesters?search={requester.Email[..20]}");
        var wildcard = await agent.Browser.GetAsync<List<RequesterReference>>("/api/v1/requesters?search=%25%25");

        Assert.Equal([requester.Id], byName.Select(p => p.Id));
        Assert.Equal([requester.Id], byEmail.Select(p => p.Id));
        Assert.Empty(wildcard);
        Assert.Equal(HttpStatusCode.BadRequest, await agent.Browser.StatusOfAsync("/api/v1/requesters?search=a"));
        Assert.Equal(HttpStatusCode.BadRequest, await agent.Browser.StatusOfAsync("/api/v1/requesters"));
        Assert.Equal(HttpStatusCode.Forbidden, await requester.Browser.StatusOfAsync("/api/v1/requesters?search=agent"));
    }

    [Fact]
    public async Task Tags_are_suggested_from_visible_tickets_only()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await admin.OpenAsync(world.It, more: new { subject = "a", description = "b", departmentId = world.It.Id, tags = new[] { "vpn" } });
        await admin.OpenAsync(world.Hr, more: new { subject = "a", description = "b", departmentId = world.Hr.Id, tags = new[] { "layoffs" } });

        Assert.Equal(["layoffs", "vpn"], await admin.Browser.GetAsync<List<string>>("/api/v1/tags"));
        Assert.Equal(["vpn"], await agent.Browser.GetAsync<List<string>>("/api/v1/tags"));
    }

    private static async Task<IEnumerable<Guid>> AssigneesAsync(Person person, string query) =>
        (await person.Browser.GetAsync<List<PersonReference>>($"/api/v1/assignees{query}")).Select(p => p.Id);
}
