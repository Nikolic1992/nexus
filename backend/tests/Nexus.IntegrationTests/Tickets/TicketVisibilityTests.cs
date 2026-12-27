using System.Net;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

/// <summary>Who sees which ticket, on every endpoint that works with one.</summary>
public sealed class TicketVisibilityTests(NexusApiFactory factory)
{
    /// <summary>A valid request for every action that takes a ticket. The next test fails when one is missing.</summary>
    private static readonly Dictionary<string, Func<Guid, int, (HttpMethod Method, string Path, object? Body)>> Requests = new()
    {
        ["GetTicket"] = (id, _) => (HttpMethod.Get, $"{id}", null),
        ["Update"] = (id, version) => (HttpMethod.Patch, $"{id}", new { version, subject = "Changed" }),
        ["Assign"] = (id, version) => (HttpMethod.Post, $"{id}/assign", new { version }),
        ["ChangeStatus"] = (id, version) => (HttpMethod.Post, $"{id}/status", new { version, status = "Open" }),
        ["Delete"] = (id, version) => (HttpMethod.Delete, $"{id}?version={version}", null),
        ["ListComments"] = (id, _) => (HttpMethod.Get, $"{id}/comments", null),
        ["AddComment"] = (id, _) => (HttpMethod.Post, $"{id}/comments", new { body = "Hello" }),
        ["ListHistory"] = (id, _) => (HttpMethod.Get, $"{id}/history", null),
        ["SearchColleagues"] = (id, _) => (HttpMethod.Get, $"{id}/colleagues", null),
        ["Watch"] = (id, _) => (HttpMethod.Put, $"{id}/watch", null),
        ["Unwatch"] = (id, _) => (HttpMethod.Delete, $"{id}/watch", null),
        ["AddRelated"] = (id, _) => (HttpMethod.Post, $"{id}/related", new { number = "NEX-999999999" }),
        ["RemoveRelated"] = (id, _) => (HttpMethod.Delete, $"{id}/related/{Guid.NewGuid()}", null),
        ["Upload"] = (id, _) => (HttpMethod.Post, $"{id}/attachments", Person.FileForm("log.txt", "hello"u8.ToArray())),
    };

    private static readonly string[] NeedsUpdate = ["Update", "Assign", "AddRelated", "RemoveRelated"];

    public static TheoryData<string> Actions => [.. Requests.Keys];

    [Fact]
    public void Every_action_that_takes_a_ticket_is_covered()
    {
        var actions = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("api/v1/tickets/{", StringComparison.Ordinal))
            .Select(e => e.Metadata.GetRequiredMetadata<ControllerActionDescriptor>().ActionName)
            .Distinct();

        Assert.Equal(Requests.Keys.Order(), actions.Order());
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task A_ticket_out_of_reach_looks_like_one_that_does_not_exist(string action)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var elsewhere = await TicketWorld.CreateAsync(factory);
        var owner = await world.AddAsync(Roles.Requester);
        var ticket = await owner.OpenAsync(world.It);
        Person[] strangers =
        [
            await world.AddAsync(Roles.Requester),
            // Listed in the right team, but without a role that works on tickets.
            await world.AddAsync(Roles.Requester, world.Desk),
            await world.AddAsync(Roles.Agent, world.People),
            await world.AddAsync(Roles.Agent),
            await world.AddAsync(Roles.Manager, world.People),
            await elsewhere.AddAsync(Roles.Agent, elsewhere.Desk),
            await elsewhere.AddAsync(Roles.SuperAdmin),
        ];

        foreach (var stranger in strangers)
        {
            // A role that lacks the permission is refused for every ticket alike, which reveals nothing.
            var isRequester = stranger.Name.StartsWith(Roles.Requester, StringComparison.Ordinal);
            var isAdmin = stranger.Name.StartsWith(Roles.SuperAdmin, StringComparison.Ordinal);
            var expected = (isRequester && NeedsUpdate.Contains(action)) || (action == "Delete" && !isAdmin)
                ? HttpStatusCode.Forbidden
                : HttpStatusCode.NotFound;

            Assert.Equal(expected, await StatusAsync(stranger, action, ticket.Id, ticket.Version));
            Assert.Equal(expected, await StatusAsync(stranger, action, Guid.NewGuid(), 1));
        }

        Assert.Equal(1, (await owner.ReadAsync(ticket.Id)).Version);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task A_requester_can_follow_and_answer_but_not_work_on_their_ticket(string action)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        // An agent who asks another department for something is a requester there.
        Person[] requesters = [await world.AddAsync(Roles.Requester), await world.AddAsync(Roles.Agent, world.People)];

        foreach (var person in requesters)
        {
            var ticket = await person.OpenAsync(world.It);
            var status = await StatusAsync(person, action, ticket.Id, ticket.Version);

            var expected = action switch
            {
                "GetTicket" or "ListComments" or "ListHistory" => HttpStatusCode.OK,
                "AddComment" or "Upload" => HttpStatusCode.Created,
                "Watch" or "Unwatch" => HttpStatusCode.NoContent,
                _ => HttpStatusCode.Forbidden,
            };
            Assert.Equal(expected, status);
        }
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task The_department_and_administrators_can_work_on_the_ticket(string action)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var owner = await world.AddAsync(Roles.Requester);
        Person[] staff =
        [
            await world.AddAsync(Roles.Agent, world.Desk),
            await world.AddAsync(Roles.Manager, world.Network),
            await world.AddAsync(Roles.Admin),
            await world.AddAsync(Roles.SuperAdmin),
        ];

        foreach (var person in staff)
        {
            var ticket = await owner.OpenAsync(world.It);
            var status = await StatusAsync(person, action, ticket.Id, ticket.Version);
            var isAdmin = person.Name.Contains("Admin", StringComparison.Ordinal);

            var expected = action switch
            {
                "AddComment" or "Upload" => HttpStatusCode.Created,
                "Watch" or "Unwatch" => HttpStatusCode.NoContent,
                "Delete" => isAdmin ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden,
                // The other ticket in these requests does not exist.
                "AddRelated" => HttpStatusCode.BadRequest,
                "RemoveRelated" => HttpStatusCode.NotFound,
                _ => HttpStatusCode.OK,
            };
            Assert.Equal(expected, status);
        }
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task A_deleted_ticket_is_gone_for_everyone(string action)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(admin, "Delete", ticket.Id, 1));

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(admin, action, ticket.Id, 2));
        Assert.Equal(0, (await ListAsync(admin)).TotalCount);
    }

    [Fact]
    public async Task The_list_holds_what_each_person_may_see()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var other = await world.AddAsync(Roles.Requester, world.Desk);
        var itAgent = await world.AddAsync(Roles.Agent, world.Desk, world.Network);
        var hrManager = await world.AddAsync(Roles.Manager, world.People);
        var both = await world.AddAsync(Roles.Manager, world.People, world.Desk);
        var newcomer = await world.AddAsync(Roles.Agent);
        var admin = await world.AddAsync(Roles.Admin);
        await requester.OpenAsync(world.It, "mine-it");
        await requester.OpenAsync(world.Hr, "mine-hr");
        await other.OpenAsync(world.It, "other-it");
        await itAgent.OpenAsync(world.Hr, "agent-hr");

        Assert.Equal(["mine-hr", "mine-it"], await SubjectsAsync(requester));
        Assert.Equal(["other-it"], await SubjectsAsync(other));
        Assert.Equal(["agent-hr", "mine-it", "other-it"], await SubjectsAsync(itAgent));
        Assert.Equal(["agent-hr", "mine-hr"], await SubjectsAsync(hrManager));
        Assert.Equal(["agent-hr", "mine-hr", "mine-it", "other-it"], await SubjectsAsync(both));
        Assert.Empty(await SubjectsAsync(newcomer));
        Assert.Equal(["agent-hr", "mine-hr", "mine-it", "other-it"], await SubjectsAsync(admin));
    }

    [Fact]
    public async Task Filters_cannot_widen_what_is_visible()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var owner = await world.AddAsync(Roles.Requester);
        var ticket = await owner.OpenAsync(world.It, "confidential");

        foreach (var filter in new[]
        {
            $"departmentId={world.It.Id}", $"requester={owner.Id}", "assignee=none", "search=confidential",
            $"search={ticket.Number}", "status=New", "priority=Medium",
        })
        {
            Assert.Equal(0, (await requester.Browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?{filter}")).TotalCount);
        }
    }

    [Fact]
    public async Task Leaving_the_team_ends_access()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await requester.OpenAsync(world.It);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(agent, "GetTicket", ticket.Id, 1));

        await factory.WithDbAsync(async db =>
        {
            db.TeamMembers.Remove(db.TeamMembers.Single(m => m.UserId == agent.Id));
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(agent, "GetTicket", ticket.Id, 1));
    }

    private static async Task<HttpStatusCode> StatusAsync(Person person, string action, Guid ticketId, int version)
    {
        var (method, path, body) = Requests[action](ticketId, version);
        using var response = await person.Browser.SendAsync(method, $"/api/v1/tickets/{path}", body);
        return response.StatusCode;
    }

    private static Task<PagedResult<TicketListItem>> ListAsync(Person person) =>
        person.Browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets");

    private static async Task<IEnumerable<string>> SubjectsAsync(Person person) =>
        (await ListAsync(person)).Items.Select(t => t.Subject).Order(StringComparer.Ordinal);
}
