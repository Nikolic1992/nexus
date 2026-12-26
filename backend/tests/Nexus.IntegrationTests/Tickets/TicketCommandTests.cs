using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketCommandTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_requester_opens_a_ticket_with_the_defaults()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);

        using var response = await requester.Browser.PostAsync("/api/v1/tickets", new
        {
            subject = "  Printer  ",
            description = "Line one\nLine two 🖨️",
            departmentId = world.It.Id,
            categoryId = world.Hardware.Id,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var ticket = await requester.Browser.GetAsync<TicketDetail>(response.Headers.Location!.PathAndQuery);

        Assert.Equal(("Printer", "Line one\nLine two 🖨️"), (ticket.Subject, ticket.Description));
        Assert.Equal((TicketStatus.New, TicketPriority.Medium, 1), (ticket.Status, ticket.Priority, ticket.Version));
        Assert.Equal((requester.Id, requester.Email), (ticket.Requester.Id, ticket.Requester.Email));
        Assert.Equal("Hardware", ticket.Category?.Name);
        Assert.Null(ticket.Assignee);
        Assert.Equal(new TicketAbilities(Edit: false, Assign: false, Reply: true, WriteNotes: false, Delete: false), ticket.Abilities);
    }

    [Fact]
    public async Task An_agent_opens_a_ticket_for_somebody_else_and_fills_in_everything()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);

        var ticket = await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Post, "/api/v1/tickets", new
        {
            subject = "Phone call",
            description = "Called about the VPN.",
            departmentId = world.It.Id,
            requesterId = requester.Id,
            teamId = world.Desk.Id,
            assigneeId = agent.Id,
            priority = "High",
            // Any offset is accepted and stored in UTC.
            dueAt = "2041-01-02T03:04:05+02:00",
            tags = new[] { "VPN", " vpn ", "Phone" },
        });

        Assert.Equal(requester.Id, ticket.Requester.Id);
        Assert.Equal((world.Desk.Id, agent.Id), (ticket.Team?.Id, ticket.Assignee?.Id));
        Assert.Equal(new DateTimeOffset(2041, 1, 2, 1, 4, 5, TimeSpan.Zero), ticket.DueAt);
        Assert.Equal(["phone", "vpn"], ticket.Tags);
        Assert.Equal(ticket.Id, (await requester.ReadAsync(ticket.Id)).Id);
        Assert.Equal(1, await factory.WithDbAsync(db =>
            db.TicketAssignments.CountAsync(a => a.TicketId == ticket.Id && a.AssigneeId == agent.Id && a.EndedAt == null, Cancellation)));
    }

    [Fact]
    public async Task Decisions_of_the_department_are_refused_from_a_requester()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var hrAgent = await world.AddAsync(Roles.Agent, world.People);
        var itAgent = await world.AddAsync(Roles.Agent, world.Desk);
        Person[] requesters = [await world.AddAsync(Roles.Requester), hrAgent];

        foreach (var person in requesters)
        {
            foreach (var (field, value) in new (string, object)[]
            {
                ("teamId", world.Desk.Id), ("assigneeId", itAgent.Id), ("requesterId", itAgent.Id),
                ("dueAt", "2041-01-01T00:00:00Z"), ("tags", new[] { "x" }),
            })
            {
                await AssertFieldAsync(person, HttpMethod.Post, "/api/v1/tickets", field, Body(world, (field, value)));
            }

            Assert.Equal(0, (await person.Browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets")).TotalCount);
        }
    }

    [Fact]
    public async Task Invalid_fields_are_named()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var elsewhere = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        var stranger = await elsewhere.AddAsync(Roles.Requester);
        var networkAgent = await world.AddAsync(Roles.Agent, world.Network);

        foreach (var (field, values) in new (string, (string, object?)[])[]
        {
            ("subject", [("subject", "  ")]),
            ("subject", [("subject", null)]),
            ("subject", [("subject", new string('x', 161))]),
            ("subject", [("subject", "two\nlines")]),
            ("description", [("description", "")]),
            ("description", [("description", new string('x', 20_001))]),
            ("description", [("description", "nul\0inside")]),
            ("departmentId", [("departmentId", Guid.Empty)]),
            ("departmentId", [("departmentId", Guid.NewGuid())]),
            ("departmentId", [("departmentId", elsewhere.It.Id)]),
            ("categoryId", [("categoryId", world.Leave.Id)]),
            ("teamId", [("teamId", world.People.Id)]),
            ("assigneeId", [("assigneeId", requester.Id)]),
            ("assigneeId", [("assigneeId", networkAgent.Id), ("teamId", world.Desk.Id)]),
            ("requesterId", [("requesterId", stranger.Id)]),
            ("dueAt", [("dueAt", "2020-01-01T00:00:00Z")]),
            ("tags", [("tags", new[] { "<script>" })]),
            ("tags", [("tags", Enumerable.Range(0, 11).Select(i => $"t{i}").ToArray())]),
            ("tags", [("tags", new string?[] { null })]),
        })
        {
            await AssertFieldAsync(admin, HttpMethod.Post, "/api/v1/tickets", field, Body(world, values));
        }

        // Text that is not valid Unicode cannot be stored, and must not end in a server error.
        using var broken = await admin.Browser.SendAsync(HttpMethod.Post, "/api/v1/tickets", new StringContent(
            $$"""{"subject":"\ud800","description":"x","departmentId":"{{world.It.Id}}"}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
    }

    [Fact]
    public async Task An_edit_changes_only_what_it_mentions()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var path = $"/api/v1/tickets/{(await agent.OpenAsync(world.It)).Id}";
        var full = await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Patch, path, new
        {
            version = 1,
            categoryId = world.Hardware.Id,
            dueAt = "2041-01-01T00:00:00Z",
            tags = new[] { "a", "b" },
            priority = "Low",
        });

        var renamed = await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Patch, path, new { version = 2, subject = "Renamed" });
        Assert.Equal("Renamed", renamed.Subject);
        Assert.Equal((full.Category, full.DueAt, full.Priority), (renamed.Category, renamed.DueAt, renamed.Priority));
        Assert.Equal(["a", "b"], renamed.Tags);

        var cleared = await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch,
            path,
            new Dictionary<string, object?> { ["version"] = 3, ["categoryId"] = null, ["dueAt"] = null, ["tags"] = new[] { "b", "c" } });
        Assert.Null(cleared.Category);
        Assert.Null(cleared.DueAt);
        Assert.Equal(["b", "c"], cleared.Tags);

        await AssertFieldAsync(agent, HttpMethod.Patch, path, "categoryId", new { version = 4, categoryId = world.Leave.Id });
        await AssertFieldAsync(agent, HttpMethod.Patch, path, "version", new { subject = "No version" });
    }

    [Fact]
    public async Task A_past_due_date_does_not_block_other_edits()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        await factory.WithDbAsync(db => db.Tickets.Where(t => t.Id == ticket.Id).ExecuteUpdateAsync(
            u => u.SetProperty(t => t.DueAt, DateTimeOffset.UtcNow.AddDays(-2)), Cancellation));
        var due = (await agent.ReadAsync(ticket.Id)).DueAt;

        var changed = await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { version = 1, subject = "Still late", dueAt = due });

        Assert.Equal(due, changed.DueAt);
    }

    [Fact]
    public async Task Assigning_and_transferring_keeps_periods_and_drops_a_foreign_category()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var first = await world.AddAsync(Roles.Agent, world.Desk);
        var second = await world.AddAsync(Roles.Manager, world.Network);
        var ticket = await admin.OpenAsync(world.It, more: new
        {
            subject = "s",
            description = "d",
            departmentId = world.It.Id,
            categoryId = world.Hardware.Id,
        });
        var path = $"/api/v1/tickets/{ticket.Id}/assign";

        await AssignAsync(new { version = 1, teamId = world.Desk.Id, assigneeId = first.Id });
        var other = await AssignAsync(new { version = 2, teamId = world.Network.Id, assigneeId = second.Id });
        Assert.Equal((world.Network.Id, second.Id, world.Hardware.Id), (other.Team!.Id, other.Assignee!.Id, other.Category!.Id));

        await AssertFieldAsync(admin, HttpMethod.Post, path, "assigneeId", new { version = 3, teamId = world.Desk.Id, assigneeId = second.Id });
        await AssertFieldAsync(admin, HttpMethod.Post, path, "teamId", new { version = 3, departmentId = world.Hr.Id, teamId = world.Desk.Id });

        var moved = await AssignAsync(new { version = 3, departmentId = world.Hr.Id });
        Assert.Equal(world.Hr.Id, moved.Department.Id);
        Assert.Null(moved.Team);
        Assert.Null(moved.Assignee);
        Assert.Null(moved.Category);

        var periods = await factory.WithDbAsync(db => db.TicketAssignments.AsNoTracking()
            .Where(a => a.TicketId == ticket.Id).OrderBy(a => a.StartedAt).ToListAsync(Cancellation));
        Assert.Equal([first.Id, second.Id], periods.Select(p => p.AssigneeId));
        Assert.Equal(periods[0].EndedAt, periods[1].StartedAt);
        Assert.NotNull(periods[1].EndedAt);

        Task<TicketDetail> AssignAsync(object body) => admin.Browser.SendAsync<TicketDetail>(HttpMethod.Post, path, body);
    }

    [Fact]
    public async Task Related_tickets_appear_on_both_sides_and_only_to_those_who_may_open_them()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var itAgent = await world.AddAsync(Roles.Agent, world.Desk);
        var it = await admin.OpenAsync(world.It);
        var hr = await admin.OpenAsync(world.Hr);
        var path = $"/api/v1/tickets/{it.Id}/related";

        await Task.WhenAll(
            admin.Browser.SendAsync<TicketDetail>(HttpMethod.Post, path, new { number = hr.Number }),
            admin.Browser.SendAsync<TicketDetail>(HttpMethod.Post, $"/api/v1/tickets/{hr.Id}/related", new { number = it.Number }));

        Assert.Equal([hr.Id], (await admin.ReadAsync(it.Id)).RelatedTickets.Select(t => t.Id));
        Assert.Equal([it.Id], (await admin.ReadAsync(hr.Id)).RelatedTickets.Select(t => t.Id));
        Assert.Empty((await itAgent.ReadAsync(it.Id)).RelatedTickets);
        Assert.Equal(2, await factory.WithDbAsync(db =>
            db.TicketHistory.CountAsync(h => h.Action == TicketAction.RelatedTicketAdded && (h.TicketId == it.Id || h.TicketId == hr.Id), Cancellation)));

        // A ticket the agent cannot see is not confirmed to exist.
        var hidden = await AssertFieldAsync(itAgent, HttpMethod.Post, path, "number", new { number = hr.Number });
        var missing = await AssertFieldAsync(itAgent, HttpMethod.Post, path, "number", new { number = "NEX-99999999" });
        Assert.Equal(hidden, missing);
        await AssertFieldAsync(itAgent, HttpMethod.Post, path, "number", new { number = it.Number });
        await AssertFieldAsync(itAgent, HttpMethod.Post, path, "number", new { number = "nonsense" });

        var removed = await admin.Browser.SendAsync<TicketDetail>(HttpMethod.Delete, $"{path}/{hr.Id}");
        Assert.Empty(removed.RelatedTickets);
        await admin.Browser.SendAsync<TicketDetail>(HttpMethod.Delete, $"{path}/{hr.Id}");
        Assert.Equal(2, await factory.WithDbAsync(db =>
            db.TicketHistory.CountAsync(h => h.Action == TicketAction.RelatedTicketRemoved && (h.TicketId == it.Id || h.TicketId == hr.Id), Cancellation)));
    }

    [Fact]
    public async Task Watching_is_personal_and_can_be_repeated()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        var path = $"/api/v1/tickets/{ticket.Id}/watch";

        await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            using var response = await agent.Browser.SendAsync(HttpMethod.Put, path);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }));

        Assert.True((await agent.ReadAsync(ticket.Id)).IsWatching);
        Assert.False((await colleague.ReadAsync(ticket.Id)).IsWatching);
        using var first = await agent.Browser.SendAsync(HttpMethod.Delete, path);
        using var second = await agent.Browser.SendAsync(HttpMethod.Delete, path);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.False((await agent.ReadAsync(ticket.Id)).IsWatching);
    }

    [Fact]
    public async Task Comments_come_newest_first_in_pages()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);

        foreach (var i in Enumerable.Range(1, 5))
        {
            await requester.SayAsync(ticket.Id, $"{i}");
        }

        var path = $"/api/v1/tickets/{ticket.Id}/comments";
        var second = await requester.Browser.GetAsync<PagedResult<TicketCommentItem>>($"{path}?pageSize=2&page=2");
        Assert.Equal(["3", "2"], second.Items.Select(c => c.Body));
        Assert.Equal(5, second.TotalCount);
        Assert.True((await requester.ReadAsync(ticket.Id)).UpdatedAt > ticket.UpdatedAt);
        await requester.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{path}?pageSize=1000");
        await AssertFieldAsync(requester, HttpMethod.Post, path, "body", new { body = " \n " });
    }

    private static Dictionary<string, object?> Body(TicketWorld world, params (string Field, object? Value)[] changes)
    {
        var body = new Dictionary<string, object?>
        {
            ["subject"] = "Subject",
            ["description"] = "Description",
            ["departmentId"] = world.It.Id,
        };

        foreach (var (field, value) in changes)
        {
            body[field] = value;
        }

        return body;
    }

    /// <summary>The request has to be refused because of this one field.</summary>
    private static async Task<string> AssertFieldAsync(Person person, HttpMethod method, string path, string field, object body)
    {
        var problem = await person.Browser.RefusedAsync(HttpStatusCode.BadRequest, method, path, body);
        var error = Assert.Single(problem.GetProperty("errors").EnumerateObject());
        Assert.Equal(field, error.Name);
        return error.Value.ToString();
    }
}
