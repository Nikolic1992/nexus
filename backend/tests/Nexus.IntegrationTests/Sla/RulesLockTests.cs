using System.Diagnostics;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;
using Npgsql;

namespace Nexus.IntegrationTests.Sla;

/// <summary>People who save a ticket while the policies are changing. A database of its own, because everybody waits.</summary>
public sealed class RulesLockTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saving_waits_for_a_long_change_and_gives_up_with_an_explanation_and_without_a_trace()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(world.It);
        var key = Guid.NewGuid().ToString();
        await using var connection = new NpgsqlConnection(factory.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);

        // Longer than the five seconds that a save with a key waits for any other lock.
        await using (var change = await connection.BeginTransactionAsync(Cancellation))
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(6001)", connection, change);
            await command.ExecuteNonQueryAsync(Cancellation);
            var opening = OpenAsync(admin, world, key);
            await Task.Delay(TimeSpan.FromSeconds(7), Cancellation);
            Assert.False(opening.IsCompleted);
            await change.CommitAsync(Cancellation);
            using var opened = await opening;
            Assert.Equal(HttpStatusCode.Created, opened.StatusCode);
        }

        key = Guid.NewGuid().ToString();

        await using (var change = await connection.BeginTransactionAsync(Cancellation))
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(6001)", connection, change);
            await command.ExecuteNonQueryAsync(Cancellation);
            var clock = Stopwatch.StartNew();
            using var refused = await OpenAsync(admin, world, key);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
            Assert.Equal("server.busy", (await BrowserClient.ProblemAsync(refused)).GetProperty("code").GetString());
            Assert.NotNull(refused.Headers.RetryAfter);
            // Once, not once for each attempt of the retry policy.
            Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(19), TimeSpan.FromSeconds(28));
            await change.RollbackAsync(Cancellation);
        }

        // The same request goes through afterwards.
        using var repeated = await OpenAsync(admin, world, key);
        Assert.Equal(HttpStatusCode.Created, repeated.StatusCode);
        Assert.Equal(2, await factory.WithDbAsync(db => db.Tickets.CountAsync(t => t.RequesterId == admin.Id, Cancellation)));
    }

    /// <summary>With many tickets and with people who keep opening more, every ticket ends up with one policy or the other.</summary>
    [Fact]
    public async Task No_ticket_is_measured_by_half_of_a_policy()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        var policy = await admin.AddPolicyAsync(world.It, 60, 240, hours: hours.Id);
        await world.FillAsync(admin, 6_000, "open");
        policy = await ChangeAsync(admin, world, policy, 61, 241);
        using var stop = new CancellationTokenSource();
        var opening = Enumerable.Range(0, 4).Select(_ => Task.Run(
            async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    await admin.OpenAsync(world.It);
                }
            },
            Cancellation)).ToList();

        for (var i = 2; i < 6; i++)
        {
            policy = await ChangeAsync(admin, world, policy, 60 + i, 240 + i);

            // Whoever looks right after the answer finds nobody left with the old one.
            var targets = await factory.WithDbAsync(db => db.SlaTracking
                .Where(s => db.Tickets.Any(t => t.Id == s.TicketId && t.OrganizationId == world.Organization.Id))
                .GroupBy(s => new { s.Kind, s.Target })
                .Select(g => new { g.Key.Kind, g.Key.Target, Count = g.Count() })
                .ToListAsync(Cancellation));
            Assert.Equal(
                [(SlaKind.FirstResponse, TimeSpan.FromMinutes(60 + i)), (SlaKind.Resolution, TimeSpan.FromMinutes(240 + i))],
                targets.Select(t => (t.Kind, t.Target)).OrderBy(t => t.Kind));
            Assert.All(targets, t => Assert.True(t.Count >= 6_000));
            Assert.Equal(targets[0].Count, targets[1].Count);
        }

        await stop.CancelAsync();
        await Task.WhenAll(opening);
    }

    private static Task<HttpResponseMessage> OpenAsync(Person person, TicketWorld world, string key) => person.Browser.SendAsync(
        HttpMethod.Post,
        "/api/v1/tickets",
        new { subject = "Waiting", description = "x", departmentId = world.It.Id },
        request => request.Headers.Add("Idempotency-Key", key));

    private static Task<SlaPolicyItem> ChangeAsync(Person admin, TicketWorld world, SlaPolicyItem policy, int firstResponse, int resolution) =>
        admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Put, $"/api/v1/sla/policies/{policy.Id}", new
        {
            name = policy.Name,
            departmentId = world.It.Id,
            businessHoursId = policy.BusinessHours.Id,
            warningPercent = 80,
            targets = policy.Targets.Select(t => new { t.Priority, firstResponseMinutes = firstResponse, resolutionMinutes = resolution }),
            version = policy.Version,
        });
}
