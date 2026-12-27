using System.Net;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Dashboard;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class QueueTests(NexusApiFactory factory, DemoOrganization demo)
{
    private const string Path = "/api/v1/queues";
    private const string Unfinished =
        "status=New&status=Open&status=Reopened&status=InProgress&status=PendingCustomer&status=PendingInternal";

    [Theory]
    [InlineData("admin", 5)]
    [InlineData("manager", 1)]
    [InlineData("agent", 1)]
    [InlineData("requester", 0)]
    [InlineData("owen.clarke", 0)]
    public async Task Each_queue_counts_what_the_list_shows(string person, int leastDepartments)
    {
        using var browser = new BrowserClient(demo.Host);
        await browser.LoginAsync($"{person}@nexus.example");

        var queues = await browser.GetAsync<List<TicketQueue>>(Path);

        Assert.True(queues.Select(q => q.Department.Id).Distinct().Count() >= leastDepartments);
        Assert.Equal(leastDepartments == 0, queues.Count == 0);

        foreach (var queue in queues)
        {
            var scope = $"departmentId={queue.Department.Id}&teamId={queue.Team?.Id.ToString() ?? "none"}";
            Assert.Equal(queue.Open, await CountAsync(browser, $"{scope}&{Unfinished}"));
            Assert.Equal(queue.Unassigned, await CountAsync(browser, $"{scope}&{Unfinished}&assignee=none"));
            Assert.Equal(queue.Overdue, await CountAsync(browser, $"{scope}&overdue=true"));
            Assert.Equal(queue.Urgent, await CountAsync(browser, $"{scope}&{Unfinished}&priority=Critical&priority=High"));
            var oldest = await browser.GetAsync<PagedResult<TicketListItem>>(
                $"/api/v1/tickets?{scope}&{Unfinished}&assignee=none&sort=createdAt&pageSize=1");
            Assert.Equal(oldest.Items.SingleOrDefault()?.CreatedAt, queue.WaitingSince);
        }
    }

    [Fact]
    public async Task Queues_belong_to_the_departments_somebody_works_in_and_start_with_what_no_team_has()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var admin = await world.AddAsync(Roles.Admin);
        await agent.OpenAsync(world.It);
        // Seen by the agent, but not theirs to handle.
        await agent.OpenAsync(world.Hr);

        Assert.Equal(
            ["IT Support -", "IT Support Network", "IT Support Service Desk"],
            Names(await agent.Browser.GetAsync<List<TicketQueue>>(Path)));
        Assert.Equal(
            ["Human Resources -", "Human Resources People Operations", "IT Support -", "IT Support Network", "IT Support Service Desk"],
            Names(await admin.Browser.GetAsync<List<TicketQueue>>(Path)));
    }

    [Fact]
    public async Task The_numbers_follow_the_tickets_at_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It, more: new
        {
            subject = "a",
            description = "x",
            departmentId = world.It.Id,
            teamId = world.Desk.Id,
        });
        var before = await DeskAsync();
        Assert.Equal((1, 1), (before.Open, before.Unassigned));
        Assert.Equal(ticket.CreatedAt, before.WaitingSince);

        await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/assign", new { version = 1, teamId = world.Desk.Id, assigneeId = agent.Id });

        var after = await DeskAsync();
        Assert.Equal((1, 0), (after.Open, after.Unassigned));
        Assert.Null(after.WaitingSince);

        async Task<TicketQueue> DeskAsync() =>
            (await agent.Browser.GetAsync<List<TicketQueue>>(Path)).Single(q => q.Team?.Id == world.Desk.Id);
    }

    [Fact]
    public async Task Signing_in_is_needed()
    {
        using var browser = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.StatusOfAsync(Path));
    }

    private static IEnumerable<string> Names(IEnumerable<TicketQueue> queues) =>
        queues.Select(q => $"{q.Department.Name} {q.Team?.Name ?? "-"}");

    private static async Task<int> CountAsync(BrowserClient browser, string filter) =>
        (await browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?pageSize=1&{filter}")).TotalCount;
}
