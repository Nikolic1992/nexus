using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class BulkTicketsTests(NexusApiFactory factory)
{
    private const string Path = "/api/v1/tickets/bulk";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("priority")]
    [InlineData("status")]
    [InlineData("placement")]
    public async Task Each_ticket_gets_the_change_a_version_a_history_entry_and_a_message(string kind)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        TicketDetail[] tickets = [await agent.OpenAsync(world.It), await agent.OpenAsync(world.It), await agent.OpenAsync(world.It)];
        var other = await agent.OpenAsync(world.It);

        var result = await BulkAsync(agent, kind switch
        {
            "priority" => new { tickets = Refs(tickets), priority = "Critical" },
            "status" => new { tickets = Refs(tickets), status = "InProgress" },
            _ => new { tickets = Refs(tickets), placement = new { departmentId = world.It.Id, teamId = world.Desk.Id, assigneeId = agent.Id } },
        });

        Assert.Equal((3, 3, 0), (result.Total, result.Changed, result.Unchanged));
        Assert.Empty(result.Failures);

        foreach (var ticket in tickets)
        {
            var now = await agent.ReadAsync(ticket.Id);
            Assert.Equal(2, now.Version);
            Assert.Equal(
                kind switch
                {
                    "priority" => (TicketPriority.Critical, TicketStatus.New, (Guid?)null, (Guid?)null),
                    "status" => (TicketPriority.Medium, TicketStatus.InProgress, null, null),
                    _ => (TicketPriority.Medium, TicketStatus.New, world.Desk.Id, agent.Id),
                },
                (now.Priority, now.Status, now.Team?.Id, now.Assignee?.Id));
            // One entry for opening the ticket, and one for the change, each with its message.
            Assert.Equal((2, 2), await RecordsAsync(ticket.Id));
        }

        Assert.Equal(1, (await agent.ReadAsync(other.Id)).Version);
    }

    [Fact]
    public async Task One_that_is_refused_does_not_stop_the_others_and_says_why()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var hr = await world.AddAsync(Roles.Agent, world.People);
        var fine = await agent.OpenAsync(world.It, "fine");
        var already = await agent.OpenAsync(world.It, "already");
        await ChangeAsync(agent, already, "InProgress");
        var stale = await agent.OpenAsync(world.It, "stale");
        await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Patch, $"/api/v1/tickets/{stale.Id}", new { version = 1, subject = "stale!" });
        var closed = await agent.OpenAsync(world.It, "closed");
        await ChangeAsync(agent, await ChangeAsync(agent, closed, "Resolved"), "Closed");
        // Agents see what they asked another department for, but do not work on it.
        var ownElsewhere = await agent.OpenAsync(world.Hr, "own request");
        var foreign = await hr.OpenAsync(world.Hr, "salary of a colleague");
        var missing = Guid.NewGuid();
        var last = await agent.OpenAsync(world.It, "last");

        var result = await BulkAsync(agent, new
        {
            status = "InProgress",
            tickets = new object[]
            {
                new { id = fine.Id, version = 1 },
                new { id = already.Id, version = 2 },
                new { id = stale.Id, version = 1 },
                new { id = closed.Id, version = 3 },
                new { id = ownElsewhere.Id, version = 1 },
                new { id = foreign.Id, version = 1 },
                new { id = missing, version = 1 },
                new { id = last.Id, version = 1 },
            },
        });

        Assert.Equal((8, 2, 1), (result.Total, result.Changed, result.Unchanged));
        Assert.Equal(
            [
                (stale.Id, stale.Number, "stale!", "concurrency.conflict"),
                (closed.Id, closed.Number, "closed", "ticket.invalid_transition"),
                (ownElsewhere.Id, ownElsewhere.Number, "own request", "auth.forbidden"),
                (foreign.Id, null, null, "resource.not_found"),
                (missing, null, null, "resource.not_found"),
            ],
            result.Failures.Select(f => (f.Id, f.Number, f.Subject, f.Code)));
        // Nothing tells a ticket that is out of reach from one that does not exist.
        Assert.Equal(result.Failures[3].Reason, result.Failures[4].Reason);
        Assert.All(result.Failures, f => Assert.EndsWith(".", f.Reason, StringComparison.Ordinal));

        Assert.Equal(TicketStatus.InProgress, (await agent.ReadAsync(fine.Id)).Status);
        Assert.Equal(TicketStatus.InProgress, (await agent.ReadAsync(last.Id)).Status);
        Assert.Equal((TicketStatus.New, 2), await StateAsync(stale.Id));
        Assert.Equal((TicketStatus.Closed, 3), await StateAsync(closed.Id));
        Assert.Equal((TicketStatus.New, 1), await StateAsync(ownElsewhere.Id));
        Assert.Equal((TicketStatus.New, 1), await StateAsync(foreign.Id));
        Assert.Equal((1, 1), await RecordsAsync(foreign.Id));
    }

    [Theory]
    [InlineData("priority", Roles.Agent, true)]
    [InlineData("priority", Roles.Manager, true)]
    [InlineData("priority", Roles.Admin, true)]
    [InlineData("priority", Roles.SuperAdmin, true)]
    [InlineData("priority", Roles.Requester, false)]
    [InlineData("status:Open", Roles.Requester, false)]
    [InlineData("status:Closed", Roles.Requester, false)]
    [InlineData("status:Reopened", Roles.Requester, true)]
    [InlineData("placement", Roles.Requester, false)]
    [InlineData("placement", Roles.Agent, true)]
    public async Task A_role_that_can_never_make_the_change_is_refused_as_a_whole(string kind, string role, bool isAllowed)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(role, world.Desk);
        var ticket = await person.OpenAsync(world.It);

        if (kind == "status:Reopened")
        {
            var admin = await world.AddAsync(Roles.Admin);
            ticket = await ChangeAsync(admin, ticket, "Resolved");
        }

        object body = kind switch
        {
            "priority" => new { tickets = Refs(ticket), priority = "High" },
            "placement" => new { tickets = Refs(ticket), placement = new { departmentId = world.It.Id, teamId = world.Desk.Id } },
            _ => new { tickets = Refs(ticket), status = kind.Split(':')[1] },
        };

        using var response = await SendAsync(person, body, NewKey());

        Assert.Equal(isAllowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(isAllowed ? ticket.Version + 1 : ticket.Version, (await person.ReadAsync(ticket.Id)).Version);
    }

    [Fact]
    public async Task A_filter_selects_what_matches_and_is_visible_when_the_request_arrives()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var hr = await world.AddAsync(Roles.Agent, world.People);
        TicketDetail[] matching = [await agent.OpenAsync(world.It, "vpn one"), await agent.OpenAsync(world.It, "vpn two")];
        var different = await agent.OpenAsync(world.It, "printer");
        var foreign = await hr.OpenAsync(world.Hr, "vpn for hr");
        var ownElsewhere = await agent.OpenAsync(world.Hr, "vpn at hr");
        // Changed after the person looked at the list. The filter has no version to compare with.
        await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{matching[0].Id}", new { version = 1, description = "More" });

        var result = await BulkAsync(agent, new { filter = new { search = "vpn", status = new[] { "New" } }, priority = "High" });

        Assert.Equal((3, 2), (result.Total, result.Changed));
        var failure = Assert.Single(result.Failures);
        Assert.Equal((ownElsewhere.Id, "auth.forbidden"), (failure.Id, failure.Code));
        Assert.Equal(TicketPriority.High, (await agent.ReadAsync(matching[0].Id)).Priority);
        Assert.Equal(TicketPriority.High, (await agent.ReadAsync(matching[1].Id)).Priority);
        Assert.Equal(1, (await agent.ReadAsync(different.Id)).Version);
        Assert.Equal((TicketStatus.New, 1), await StateAsync(foreign.Id));
    }

    [Fact]
    public async Task Every_filter_of_the_list_selects_the_same_tickets_here()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Post, "/api/v1/tickets", new
        {
            subject = "a",
            description = "x",
            departmentId = world.It.Id,
            priority = "Critical",
            teamId = world.Desk.Id,
            assigneeId = agent.Id,
            categoryId = world.Hardware.Id,
            tags = new[] { "vpn" },
            dueAt = DateTimeOffset.UtcNow.AddDays(2),
        });
        var b = await agent.OpenAsync(world.It, "b");
        var c = await agent.OpenAsync(world.It, "c");
        await factory.WithDbAsync(db => db.Tickets.Where(t => t.Id == b.Id).ExecuteUpdateAsync(
            u => u.SetProperty(t => t.DueAt, DateTimeOffset.UtcNow.AddDays(-1)).SetProperty(t => t.CreatedAt, DateTimeOffset.UtcNow.AddDays(-40)),
            Cancellation));
        await ChangeAsync(agent, c, "Resolved");
        // Anything but new, for the request below.
        await factory.WithDbAsync(db => db.Tickets.Where(t => t.DepartmentId == world.It.Id && t.Status == TicketStatus.New)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, TicketStatus.Open), Cancellation));
        using var watching = await agent.Browser.SendAsync(HttpMethod.Put, $"/api/v1/tickets/{b.Id}/watch");
        // As in the organisation's time zone, whatever day it is in London.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade")).DateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        foreach (var (json, query) in new[]
        {
            ("""{}""", ""),
            ("""{"search":"b"}""", "search=b"),
            ("""{"status":["Resolved","Closed"]}""", "status=Resolved&status=Closed"),
            ("""{"priority":["Critical"]}""", "priority=Critical"),
            ($$"""{"teamId":["none"]}""", "teamId=none"),
            ($$"""{"teamId":["{{world.Desk.Id}}"]}""", $"teamId={world.Desk.Id}"),
            ($$"""{"departmentId":["{{world.It.Id}}"]}""", $"departmentId={world.It.Id}"),
            ($$"""{"categoryId":["{{world.Hardware.Id}}"]}""", $"categoryId={world.Hardware.Id}"),
            ("""{"assignee":["me"]}""", "assignee=me"),
            ("""{"assignee":["none"]}""", "assignee=none"),
            ("""{"requester":"me"}""", "requester=me"),
            ("""{"tag":["vpn"]}""", "tag=vpn"),
            ("""{"watching":true}""", "watching=true"),
            ("""{"overdue":true}""", "overdue=true"),
            ("""{"dueSoon":true}""", "dueSoon=true"),
            ($$"""{"createdFrom":"{{today}}","createdTo":"{{today}}"}""", $"createdFrom={today}&createdTo={today}"),
            ($$"""{"resolvedFrom":"{{today}}","resolvedTo":"{{today}}"}""", $"resolvedFrom={today}&resolvedTo={today}"),
            ("""{"status":null,"tag":null}""", ""),
        })
        {
            var expected = await agent.Browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?{query}");
            // No ticket can become new again, so this changes nothing and names every ticket it was tried on.
            var result = await BulkAsync(agent, new { filter = JsonSerializer.Deserialize<JsonElement>(json), status = "New" });
            Assert.Equal(
                (json, string.Concat(expected.Items.Select(t => t.Subject).Order(StringComparer.Ordinal))),
                (json, string.Concat(result.Failures.Select(f => f.Subject).Order(StringComparer.Ordinal))));
        }
    }

    [Theory]
    [InlineData("""{"priority":"High"}""", "tickets")]
    [InlineData("""{"tickets":[{"id":"{id}","version":1}],"filter":{},"priority":"High"}""", "tickets")]
    [InlineData("""{"tickets":[],"priority":"High"}""", "tickets")]
    [InlineData("""{"tickets":[{"id":"{id}"}],"priority":"High"}""", "tickets")]
    [InlineData("""{"tickets":[null],"priority":"High"}""", "tickets")]
    [InlineData("""{"tickets":[{"id":"{id}","version":1},{"id":"{id}","version":1}],"priority":"High"}""", "tickets")]
    [InlineData("""{"tickets":[{"id":"{id}","version":1}]}""", "status")]
    [InlineData("""{"tickets":[{"id":"{id}","version":1}],"priority":"High","status":"Open"}""", "status")]
    [InlineData("""{"filter":{"assignee":["somebody"]},"priority":"High"}""", "filter.assignee")]
    [InlineData("""{"filter":{"search":"a\u0000b"},"priority":"High"}""", "filter.search")]
    [InlineData("""{"filter":{"stauts":["New"]},"priority":"High"}""", null)]
    [InlineData("""{"filter":{"page":2},"priority":"High"}""", null)]
    [InlineData("""{"filter":{"status":["Unknown"]},"priority":"High"}""", null)]
    [InlineData("""{"tickets":[{"id":"{id}","version":1}],"priority":"High","delete":true}""", null)]
    [InlineData("""{"tickets":[{"id":"{id}","version":1}],"priority":"Unknown"}""", null)]
    [InlineData("""{"tickets":[{"id":"{id}","version":1}],"placement":{"departmentId":"00000000-0000-0000-0000-000000000001"}}""", "departmentId")]
    public async Task A_request_that_is_not_clear_changes_nothing(string json, string? field)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);
        var body = JsonSerializer.Deserialize<JsonElement>(json.Replace("{id}", ticket.Id.ToString(), StringComparison.Ordinal));

        using var response = await SendAsync(admin, body, NewKey());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await BrowserClient.ProblemAsync(response);

        if (field is not null)
        {
            Assert.Contains(field, problem.GetProperty("errors").EnumerateObject().Select(e => e.Name));
        }

        Assert.Equal(1, (await admin.ReadAsync(ticket.Id)).Version);
    }

    [Fact]
    public async Task A_request_without_a_key_is_refused()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);

        var problem = await admin.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, Path, new { tickets = Refs(ticket), priority = "High" });

        Assert.True(problem.GetProperty("errors").TryGetProperty("idempotencyKey", out _));
        Assert.Equal(1, (await admin.ReadAsync(ticket.Id)).Version);
    }

    [Fact]
    public async Task Five_hundred_tickets_are_the_limit()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.FillAsync(admin, 501, "crowd");

        using var tooMany = await SendAsync(admin, new { filter = new { search = "crowd" }, priority = "High" }, NewKey());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooMany.StatusCode);
        Assert.Equal("bulk.too_many_tickets", (await BrowserClient.ProblemAsync(tooMany)).GetProperty("code").GetString());
        Assert.Equal(0, await CountAsync(admin, "priority=High"));

        var refs = Enumerable.Range(0, 501).Select(_ => new { id = Guid.NewGuid(), version = 1 });
        using var listed = await SendAsync(admin, new { tickets = refs, priority = "High" }, NewKey());
        Assert.Equal(HttpStatusCode.BadRequest, listed.StatusCode);

        // One fewer, and all of them change.
        var first = (await admin.Browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets?pageSize=1")).Items[0];
        await admin.Browser.SendAsync<TicketDetail>(HttpMethod.Patch, $"/api/v1/tickets/{first.Id}", new { first.Version, subject = "alone" });
        var all = await BulkAsync(admin, new { filter = new { search = "crowd" }, priority = "High" });
        Assert.Equal((500, 500), (all.Total, all.Changed));
        Assert.Equal(500, await CountAsync(admin, "priority=High"));
    }

    [Fact]
    public async Task A_repeated_request_changes_nothing_twice_and_nothing_new()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        TicketDetail[] tickets = [await agent.OpenAsync(world.It), await agent.OpenAsync(world.It)];
        var key = NewKey();
        var body = new { filter = new { status = new[] { "New" } }, priority = "High" };

        var first = await BulkAsync(agent, body, key);
        // It matches the same filter, but arrived after the person decided.
        var later = await agent.OpenAsync(world.It);
        // Somebody has changed their mind since. The repeat must not undo that.
        await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{tickets[0].Id}", new { version = 2, priority = "Low" });
        var second = await BulkAsync(agent, body, key);

        Assert.Equivalent(first, second, strict: true);
        Assert.Equal((2, 2), (second.Total, second.Changed));
        Assert.Equal((TicketPriority.Low, 3), ((await agent.ReadAsync(tickets[0].Id)).Priority, (await agent.ReadAsync(tickets[0].Id)).Version));
        Assert.Equal(2, (await agent.ReadAsync(tickets[1].Id)).Version);
        Assert.Equal(1, (await agent.ReadAsync(later.Id)).Version);

        using var different = await SendAsync(agent, new { body.filter, priority = "Critical" }, key);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, different.StatusCode);
    }

    [Fact]
    public async Task Simultaneous_repeats_change_each_ticket_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var tickets = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => agent.OpenAsync(world.It)));
        var key = NewKey();
        var body = new { tickets = Refs(tickets), status = "Open" };

        // Two, because one person may not run more bulk changes at a time.
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => BulkAsync(agent, body, key)));

        Assert.All(results, r => Assert.Equal((12, 12, 0), (r.Total, r.Changed, r.Failures.Count)));

        foreach (var ticket in tickets)
        {
            Assert.Equal((TicketStatus.Open, 2), await StateAsync(ticket.Id));
            Assert.Equal((2, 2), await RecordsAsync(ticket.Id));
        }
    }

    [Fact]
    public async Task Of_two_bulk_changes_and_an_edit_at_the_same_time_each_ticket_takes_exactly_one()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var first = await world.AddAsync(Roles.Agent, world.Desk);
        var second = await world.AddAsync(Roles.Manager, world.Network);
        var third = await world.AddAsync(Roles.Admin);
        var tickets = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => first.OpenAsync(world.It)));

        var bulks = Task.WhenAll(
            BulkAsync(first, new { tickets = Refs(tickets), priority = "Critical" }),
            // From the other end, so that the two meet, and would wait for each other if they held locks.
            BulkAsync(second, new { tickets = Refs([.. tickets.Reverse()]), status = "InProgress" }));
        var edits = Task.WhenAll(tickets.Select(async t =>
        {
            using var response = await third.Browser.SendAsync(
                HttpMethod.Patch, $"/api/v1/tickets/{t.Id}", new { version = 1, subject = "Edited" });
            return response.StatusCode;
        }));
        var results = await bulks;
        var statuses = await edits;

        Assert.All(results.SelectMany(r => r.Failures), f => Assert.Equal("concurrency.conflict", f.Code));
        Assert.All(results, r => Assert.Equal(20, r.Changed + r.Failures.Count));
        Assert.All(statuses, s => Assert.True(s is HttpStatusCode.OK or HttpStatusCode.Conflict));
        Assert.Equal(20, results.Sum(r => r.Changed) + statuses.Count(s => s == HttpStatusCode.OK));

        foreach (var ticket in tickets)
        {
            Assert.Equal(2, (await StateAsync(ticket.Id)).Version);
            Assert.Equal((2, 2), await RecordsAsync(ticket.Id));
        }
    }

    [Fact]
    public async Task A_request_that_broke_off_is_completed_by_repeating_it()
    {
        var fault = new FailingSave();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.ConfigureDbContext<NexusDbContext>(options => options.AddInterceptors(fault))));
        using var world = await TicketWorld.CreateAsync(host);
        var admin = await world.AddAsync(Roles.Admin);
        TicketDetail[] tickets = [await admin.OpenAsync(world.It), await admin.OpenAsync(world.It), await admin.OpenAsync(world.It)];
        var key = NewKey();
        var body = new { filter = new { status = new[] { "New" } }, status = "Open" };

        fault.FailAt = 3;
        using var broken = await SendAsync(admin, body, key);
        Assert.Equal(HttpStatusCode.InternalServerError, broken.StatusCode);
        Assert.Equal(2, await CountAsync(admin, "status=Open"));
        await admin.OpenAsync(world.It, "Matches, but came later");

        var result = await BulkAsync(admin, body, key);

        Assert.Equal((3, 3, 0), (result.Total, result.Changed, result.Failures.Count));
        Assert.Equal(3, await CountAsync(admin, "status=Open"));

        foreach (var ticket in tickets)
        {
            Assert.Equal((2, 2), await RecordsAsync(ticket.Id));
        }
    }

    [Fact]
    public async Task A_placement_moves_tickets_to_another_department_as_one_by_one()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It, more: new
        {
            subject = "Moving",
            description = "x",
            departmentId = world.It.Id,
            categoryId = world.Hardware.Id,
            teamId = world.Desk.Id,
            assigneeId = agent.Id,
        });
        var admin = await world.AddAsync(Roles.Admin);

        // A team of another department. It would be wrong for every ticket, so it is not reported for each.
        using var wrong = await SendAsync(
            agent, new { tickets = Refs(ticket), placement = new { departmentId = world.Hr.Id, teamId = world.Desk.Id } }, NewKey());
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var result = await BulkAsync(agent, new { tickets = Refs(ticket), placement = new { departmentId = world.Hr.Id, teamId = world.People.Id } });

        Assert.Equal(1, result.Changed);
        var moved = await admin.ReadAsync(ticket.Id);
        Assert.Equal((world.Hr.Id, world.People.Id), (moved.Department.Id, moved.Team!.Id));
        Assert.Null(moved.Assignee);
        Assert.Null(moved.Category);
    }

    private static object[] Refs(params TicketDetail[] tickets) => [.. tickets.Select(t => new { id = t.Id, version = t.Version })];

    private static string NewKey() => Guid.NewGuid().ToString();

    private static Task<HttpResponseMessage> SendAsync(Person person, object body, string key) =>
        person.Browser.SendAsync(HttpMethod.Post, Path, body, request => request.Headers.Add("Idempotency-Key", key));

    private static async Task<BulkResult> BulkAsync(Person person, object body, string? key = null)
    {
        using var response = await SendAsync(person, body, key ?? NewKey());
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(Cancellation)}");
        return (await response.Content.ReadFromJsonAsync<BulkResult>(TestJson.Options, Cancellation))!;
    }

    private static Task<TicketDetail> ChangeAsync(Person person, TicketDetail ticket, string status) =>
        person.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/status", new { ticket.Version, status });

    private static async Task<int> CountAsync(Person person, string filter) =>
        (await person.Browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?pageSize=1&{filter}")).TotalCount;

    private Task<(TicketStatus Status, int Version)> StateAsync(Guid ticketId) => factory.WithDbAsync(async db =>
    {
        var ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticketId, Cancellation);
        return (ticket.Status, ticket.Version);
    });

    private Task<(int History, int Messages)> RecordsAsync(Guid ticketId) => factory.WithDbAsync(async db =>
    {
        var payload = $$"""{"ticketId":"{{ticketId}}"}""";
        return (
            await db.TicketHistory.CountAsync(h => h.TicketId == ticketId, Cancellation),
            await db.OutboxMessages.CountAsync(m => EF.Functions.JsonContains(m.Payload, payload), Cancellation));
    });

    /// <summary>Fails one save, counted from when it was set, after its statements have run.</summary>
    private sealed class FailingSave : SaveChangesInterceptor
    {
        public int FailAt { get; set; }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
            FailAt > 0 && --FailAt == 0
                ? throw new InvalidOperationException("Injected by a test.")
                : ValueTask.FromResult(result);
    }
}
