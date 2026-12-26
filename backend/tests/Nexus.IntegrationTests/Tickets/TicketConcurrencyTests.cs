using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Npgsql;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketConcurrencyTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_second_of_two_edits_based_on_the_same_version_is_refused()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var first = await world.AddAsync(Roles.Agent, world.Desk);
        var second = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await first.OpenAsync(world.It);
        var path = $"/api/v1/tickets/{ticket.Id}";

        var changed = await first.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, path, new { version = 1, subject = "First" });
        var problem = await second.Browser.RefusedAsync(
            HttpStatusCode.Conflict, HttpMethod.Patch, path, new { version = 1, subject = "Second" });

        Assert.Equal(2, changed.Version);
        Assert.Equal("concurrency.conflict", problem.GetProperty("code").GetString());
        Assert.Equal("First", (await second.ReadAsync(ticket.Id)).Subject);
    }

    [Theory]
    [InlineData("PATCH", "", """{"version":1,"priority":"High"}""")]
    [InlineData("POST", "/assign", """{"version":1,"teamId":"{team}"}""")]
    [InlineData("POST", "/status", """{"version":1,"status":"Open"}""")]
    [InlineData("DELETE", "?version=1", null)]
    public async Task Of_many_simultaneous_changes_to_one_version_exactly_one_is_made(string method, string path, string? json)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);
        var body = json is null
            ? (JsonElement?)null
            : JsonSerializer.Deserialize<JsonElement>(json.Replace("{team}", world.Desk.Id.ToString(), StringComparison.Ordinal));

        var statuses = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var response = await admin.Browser.SendAsync(
                new HttpMethod(method), $"/api/v1/tickets/{ticket.Id}{path}", body);
            return response.StatusCode;
        }));

        Assert.Single(statuses, status => (int)status is >= 200 and < 300);
        // Whoever comes after a deletion does not find the ticket any more.
        Assert.All(
            statuses.Where(status => (int)status >= 300),
            status => Assert.True(status == HttpStatusCode.Conflict || (method == "DELETE" && status == HttpStatusCode.NotFound)));

        var (version, entries) = await factory.WithDbAsync(async db => (
            await db.Tickets.Where(t => t.Id == ticket.Id).Select(t => t.Version).SingleAsync(Cancellation),
            await db.TicketHistory.CountAsync(h => h.TicketId == ticket.Id, Cancellation)));
        Assert.Equal(2, version);
        Assert.Equal(2, entries);
    }

    [Fact]
    public async Task Replies_do_not_get_in_the_way_of_an_edit()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);

        await agent.SayAsync(ticket.Id, "A reply in the meantime");
        var changed = await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { ticket.Version, subject = "Changed" });

        Assert.Equal("Changed", changed.Subject);
    }

    [Fact]
    public async Task Tickets_created_at_the_same_time_get_different_numbers()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);

        var tickets = await Task.WhenAll(Enumerable.Range(0, 25).Select(i => requester.OpenAsync(world.It, $"Parallel {i}")));

        Assert.Equal(25, tickets.Select(t => t.Number).Distinct().Count());
        Assert.All(tickets, t => Assert.Matches("^NEX-[0-9]{6,}$", t.Number));
    }

    [Fact]
    public async Task A_repeated_request_returns_the_first_ticket()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var key = Guid.NewGuid().ToString();

        using var first = await CreateAsync(requester, world, key);
        using var second = await CreateAsync(requester, world, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        // Compared as JSON: PostgreSQL stores the answer with its keys in another order.
        Assert.True(JsonElement.DeepEquals(await JsonAsync(first), await JsonAsync(second)));
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(1, await CountAsync(requester));
    }

    [Fact]
    public async Task Simultaneous_requests_with_one_key_create_one_ticket()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var key = Guid.NewGuid().ToString();

        var ids = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
        {
            using var response = await CreateAsync(requester, world, key);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await JsonAsync(response)).GetProperty("id").GetGuid();
        }));

        Assert.Single(ids.Distinct());
        Assert.Equal(1, await CountAsync(requester));
        Assert.Equal(1, await factory.WithDbAsync(db => db.TicketHistory.CountAsync(h => h.TicketId == ids[0], Cancellation)));
    }

    [Fact]
    public async Task Without_a_key_every_request_creates_a_ticket()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);

        await requester.OpenAsync(world.It);
        await requester.OpenAsync(world.It);

        Assert.Equal(2, await CountAsync(requester));
    }

    [Fact]
    public async Task A_key_belongs_to_one_request_of_one_person()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var other = await world.AddAsync(Roles.Requester);
        var key = Guid.NewGuid().ToString();
        using var first = await CreateAsync(requester, world, key);

        using var different = await CreateAsync(requester, world, key, "Something else");
        using var byOther = await CreateAsync(other, world, key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, different.StatusCode);
        Assert.Equal("idempotency.key_reused", (await BrowserClient.ProblemAsync(different)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, byOther.StatusCode);
        Assert.NotEqual((await JsonAsync(first)).GetProperty("id").GetGuid(), (await JsonAsync(byOther)).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task A_refused_request_does_not_use_up_its_key()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var key = Guid.NewGuid().ToString();
        var body = new { subject = "A", description = "B", departmentId = world.It.Id, categoryId = world.Leave.Id };

        using var refused = await SendWithKeyAsync(requester, "/api/v1/tickets", key, body);
        using var corrected = await CreateAsync(requester, world, key);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
    }

    [Fact]
    public async Task A_reply_sent_twice_appears_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);
        var other = await requester.OpenAsync(world.It);
        var key = Guid.NewGuid().ToString();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var response = await SendWithKeyAsync(
                requester, $"/api/v1/tickets/{ticket.Id}/comments", key, new { body = "Any news?" });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }));

        var comments = await requester.Browser.GetAsync<PagedResult<TicketCommentItem>>($"/api/v1/tickets/{ticket.Id}/comments");
        Assert.Equal(1, comments.TotalCount);

        // The same text on another ticket is another request.
        using var elsewhere = await SendWithKeyAsync(
            requester, $"/api/v1/tickets/{other.Id}/comments", key, new { body = "Any news?" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, elsewhere.StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("has spaces in it")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task A_malformed_key_is_refused(string key)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);

        using var response = await CreateAsync(requester, world, key);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAsync(requester));
    }

    [Fact]
    public async Task A_key_can_be_used_again_after_a_day()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var key = Guid.NewGuid().ToString();
        using var first = await CreateAsync(requester, world, key);

        var record = await factory.WithDbAsync(db => db.IdempotencyRecords.SingleAsync(r => r.Key == key, Cancellation));
        Assert.Equal(TimeSpan.FromHours(24), record.ExpiresAt - record.CreatedAt);
        await factory.WithDbAsync(db => db.IdempotencyRecords.Where(r => r.Key == key)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.ExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1)), Cancellation));
        using var second = await CreateAsync(requester, world, key);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(2, await CountAsync(requester));
    }

    [Fact]
    public async Task A_repeat_does_not_wait_forever_for_a_slow_first_request()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var key = Guid.NewGuid().ToString();

        // Holds the key as a request would that has not finished yet.
        await using var connection = new NpgsqlConnection(factory.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        await using var claim = new NpgsqlCommand(
            """
            INSERT INTO nexus.idempotency_records (user_id, key, request_hash, response_body, created_at, expires_at)
            VALUES (@user, @key, '\x00', 'null', now(), now() + interval '1 day')
            """,
            connection,
            transaction);
        claim.Parameters.AddWithValue("user", requester.Id);
        claim.Parameters.AddWithValue("key", key);
        await claim.ExecuteNonQueryAsync(Cancellation);

        using var waiting = await CreateAsync(requester, world, key);
        await transaction.RollbackAsync(Cancellation);
        using var retried = await CreateAsync(requester, world, key);

        Assert.Equal(HttpStatusCode.Conflict, waiting.StatusCode);
        Assert.Equal("idempotency.in_progress", (await BrowserClient.ProblemAsync(waiting)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
    }

    [Fact]
    public async Task A_reply_cannot_slip_into_a_ticket_that_is_being_closed()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        await factory.WithDbAsync(db => db.Tickets.Where(t => t.Id == ticket.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.Status, TicketStatus.Resolved), Cancellation));

        await Task.WhenAll(
            agent.Browser.SendAsync<TicketDetail>(
                HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/status", new { ticket.Version, status = "Closed" }),
            Task.WhenAll(Enumerable.Range(0, 6).Select(async i =>
            {
                using var response = await agent.Browser.PostAsync(
                    $"/api/v1/tickets/{ticket.Id}/comments", new { body = $"Reply {i}" });
                Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity });
            })));

        // Whatever got in was saved before the ticket closed.
        var actions = await factory.WithDbAsync(db => db.TicketHistory
            .Where(h => h.TicketId == ticket.Id)
            .Select(h => new { h.Action, h.OccurredAt })
            .ToListAsync(Cancellation));
        await agent.Browser.RefusedAsync(
            HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/comments", new { body = "Late" });
        Assert.Single(actions, a => a.Action == TicketAction.StatusChanged);
    }

    private static Task<HttpResponseMessage> CreateAsync(
        Person person, TicketWorld world, string key, string subject = "Printer is on fire") =>
        SendWithKeyAsync(person, "/api/v1/tickets", key, new { subject, description = "Smoke.", departmentId = world.It.Id });

    private static Task<HttpResponseMessage> SendWithKeyAsync(Person person, string path, string key, object body) =>
        person.Browser.SendAsync(HttpMethod.Post, path, body, request => request.Headers.Add("Idempotency-Key", key));

    private static Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);

    private static async Task<int> CountAsync(Person person) =>
        (await person.Browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets")).TotalCount;
}
