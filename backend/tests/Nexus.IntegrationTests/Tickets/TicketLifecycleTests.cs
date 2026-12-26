using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketLifecycleTests(NexusApiFactory factory)
{
    /// <summary>Written out again from docs/product-requirements.md, so that a slip in the code shows up here.</summary>
    private static readonly Dictionary<TicketStatus, string> Documented = new()
    {
        [TicketStatus.New] = "Open InProgress Resolved",
        [TicketStatus.Open] = "InProgress PendingCustomer PendingInternal Resolved",
        [TicketStatus.InProgress] = "Open PendingCustomer PendingInternal Resolved",
        [TicketStatus.PendingCustomer] = "InProgress Resolved",
        [TicketStatus.PendingInternal] = "InProgress Resolved",
        [TicketStatus.Resolved] = "Closed Reopened",
        [TicketStatus.Closed] = "Reopened",
        [TicketStatus.Reopened] = "InProgress PendingCustomer PendingInternal Resolved",
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<TicketStatus> Statuses => [.. Enum.GetValues<TicketStatus>()];

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task Only_the_documented_transitions_are_possible(TicketStatus from)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        var allowed = Documented[from].Split(' ').Select(Enum.Parse<TicketStatus>).ToHashSet();
        var version = 1;

        foreach (var to in Enum.GetValues<TicketStatus>())
        {
            await PutInAsync(ticket.Id, from);
            var before = await agent.ReadAsync(ticket.Id);
            Assert.Equal(allowed, before.AllowedStatuses.ToHashSet());

            using var response = await agent.Browser.PostAsync($"/api/v1/tickets/{ticket.Id}/status", new { version, status = to });
            var after = await agent.ReadAsync(ticket.Id);

            if (allowed.Contains(to))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(to, after.Status);
                Assert.Equal(++version, after.Version);
            }
            else
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
                Assert.Equal(
                    "ticket.invalid_transition", (await BrowserClient.ProblemAsync(response)).GetProperty("code").GetString());
                Assert.Equal((from, version), (after.Status, after.Version));
            }
        }

        // One entry for creating it and one per successful change.
        var history = await agent.Browser.GetAsync<PagedResult<TicketHistoryItem>>($"/api/v1/tickets/{ticket.Id}/history");
        Assert.Equal(1 + allowed.Count, history.TotalCount);
    }

    [Fact]
    public async Task Requesters_can_reopen_but_not_move_their_ticket_otherwise()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);
        Assert.Empty(ticket.AllowedStatuses);

        await PutInAsync(ticket.Id, TicketStatus.Resolved);
        Assert.Equal([TicketStatus.Reopened], (await requester.ReadAsync(ticket.Id)).AllowedStatuses);
        await requester.Browser.RefusedAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/status", new { version = 1, status = "Closed" });

        var reopened = await requester.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/status", new { version = 1, status = "Reopened" });

        Assert.Equal(TicketStatus.Reopened, reopened.Status);
        Assert.Empty(reopened.AllowedStatuses);
    }

    [Fact]
    public async Task Resolution_and_closing_times_follow_the_status()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);

        var resolved = await MoveAsync(agent, ticket, "Resolved");
        var closed = await MoveAsync(agent, resolved, "Closed");
        var reopened = await MoveAsync(agent, closed, "Reopened");

        Assert.NotNull(resolved.ResolvedAt);
        Assert.Null(resolved.ClosedAt);
        Assert.NotNull(closed.ClosedAt);
        Assert.Equal((null, null), (reopened.ResolvedAt, reopened.ClosedAt));
    }

    [Fact]
    public async Task A_closed_ticket_accepts_no_change_until_it_is_reopened()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);
        var other = await admin.OpenAsync(world.It);
        await PutInAsync(ticket.Id, TicketStatus.Closed);
        var path = $"/api/v1/tickets/{ticket.Id}";

        foreach (var (method, address, body) in new (HttpMethod, string, object)[]
        {
            (HttpMethod.Patch, path, new { version = 1, subject = "New" }),
            (HttpMethod.Post, $"{path}/assign", new { version = 1, teamId = world.Desk.Id }),
            (HttpMethod.Post, $"{path}/comments", new { body = "Hello" }),
            (HttpMethod.Post, $"{path}/comments", new { body = "Hello", isInternal = true }),
            (HttpMethod.Post, $"{path}/attachments", Person.FileForm("a.txt", "x"u8.ToArray())),
            (HttpMethod.Post, $"{path}/related", new { number = other.Number }),
        })
        {
            var problem = await admin.Browser.RefusedAsync(HttpStatusCode.UnprocessableEntity, method, address, body);
            Assert.Equal("ticket.closed", problem.GetProperty("code").GetString());
        }

        var closed = await admin.ReadAsync(ticket.Id);
        Assert.Equal(new TicketAbilities(Edit: false, Assign: false, Reply: false, WriteNotes: false, Delete: true), closed.Abilities);

        await MoveAsync(admin, closed, "Reopened");
        await admin.SayAsync(ticket.Id, "Hello again");
    }

    private static Task<TicketDetail> MoveAsync(Person person, TicketDetail ticket, string status) =>
        person.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/status", new { ticket.Version, status });

    private Task<int> PutInAsync(Guid ticketId, TicketStatus status) => factory.WithDbAsync(db =>
        db.Tickets.Where(t => t.Id == ticketId).ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, status), Cancellation));
}
