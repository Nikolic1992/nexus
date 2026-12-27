using System.Net;
using Microsoft.AspNetCore.Hosting;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;
using Npgsql;

namespace Nexus.IntegrationTests.Api;

/// <summary>Limits beyond signing in. The other tests share one address and few people, so they run without them.</summary>
public sealed class RateLimitTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_person_can_open_tickets_and_reply_only_so_often_and_others_do_not_notice()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:SubmissionsPerMinute", "3"));
        using var world = await TicketWorld.CreateAsync(host);
        var eager = await world.AddAsync(Roles.Requester);
        var calm = await world.AddAsync(Roles.Requester);
        var ticket = await eager.OpenAsync(world.It);
        await eager.SayAsync(ticket.Id, "One.");
        await eager.SayAsync(ticket.Id, "Two.");

        using var refused = await eager.Browser.PostAsync($"/api/v1/tickets/{ticket.Id}/comments", new { body = "Three.", isInternal = false });

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        Assert.Equal("request.rate_limited", (await BrowserClient.ProblemAsync(refused)).GetProperty("code").GetString());
        await eager.Browser.RefusedAsync(
            HttpStatusCode.TooManyRequests, HttpMethod.Post, "/api/v1/tickets", new { subject = "x", description = "x", departmentId = world.It.Id });
        await eager.ReadAsync(ticket.Id);
        await calm.OpenAsync(world.It);
    }

    [Fact]
    public async Task One_person_can_upload_only_so_many_files()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:UploadsPerMinute", "2"));
        using var world = await TicketWorld.CreateAsync(host);
        var person = await world.AddAsync(Roles.Requester);
        var ticket = await person.OpenAsync(world.It);
        await person.AttachAsync(ticket.Id, "a.txt", "a"u8.ToArray());
        await person.AttachAsync(ticket.Id, "b.txt", "b"u8.ToArray());

        using var form = Person.FileForm("c.txt", "c"u8.ToArray());
        await person.Browser.RefusedAsync(HttpStatusCode.TooManyRequests, HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/attachments", form);

        Assert.Equal(["a.txt", "b.txt"], (await person.ReadAsync(ticket.Id)).Attachments.Select(a => a.FileName));
    }

    [Fact]
    public async Task One_person_runs_two_bulk_changes_at_a_time()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var other = await world.AddAsync(Roles.Admin);
        var held = await admin.OpenAsync(world.It);
        var free = await admin.OpenAsync(world.It);
        await using var connection = new NpgsqlConnection(factory.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        await using var command = new NpgsqlCommand("SELECT 1 FROM nexus.tickets WHERE id = $1 FOR UPDATE", connection, transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = held.Id });
        await command.ExecuteNonQueryAsync(Cancellation);

        var running = Enumerable.Range(0, 2).Select(_ => ChangeAsync(admin, held)).ToList();
        await Task.Delay(500, Cancellation);
        using var third = await ChangeAsync(admin, free);
        using var byOther = await ChangeAsync(other, free);
        await transaction.RollbackAsync(Cancellation);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byOther.StatusCode);

        foreach (var response in await Task.WhenAll(running))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            response.Dispose();
        }
    }

    private static Task<HttpResponseMessage> ChangeAsync(Person person, TicketDetail ticket) => person.Browser.SendAsync(
        HttpMethod.Post,
        "/api/v1/tickets/bulk",
        new { tickets = new[] { new { ticket.Id, ticket.Version } }, priority = "High" },
        request => request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString()));
}
