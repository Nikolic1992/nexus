using Microsoft.EntityFrameworkCore;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.Infrastructure.Automation;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Operations;

public sealed class CleanupTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_what_nobody_needs_any_more_is_removed()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var rule = await admin.AddRuleAsync("All of IT", new { departmentId = world.It.Id, setPriority = "High" });
        var ticket = await admin.OpenAsync(world.It);
        await factory.RunJobsAsync();
        await factory.DeliverAsync();
        await factory.WithDbAsync(async db =>
        {
            await AddMessagesAsync(db, 8, "delivered long ago");
            await AddMessagesAsync(db, 6, "delivered lately");
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.outbox_messages (id, type, payload, occurred_at, attempts, next_attempt_at, failed_at)
                VALUES (gen_random_uuid(), 'given up', {"{}"}::jsonb, now() - interval '1 year', 8, now() - interval '1 year', now() - interval '1 year'),
                    (gen_random_uuid(), 'waiting', {"{}"}::jsonb, now() - interval '1 year', 1, now() - interval '1 year', NULL)
                """,
                Cancellation);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.idempotency_records (user_id, key, request_hash, response_body, created_at, expires_at)
                VALUES ({admin.Id}, 'expired-key', {new byte[32]}, 'null'::jsonb, now() - interval '25 hours', now() - interval '1 hour'),
                    ({admin.Id}, 'current-key', {new byte[32]}, 'null'::jsonb, now(), now() + interval '1 hour')
                """,
                Cancellation);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.workflow_executions (id, event_id, rule_id, ticket_id, outcome, detail, occurred_at)
                SELECT gen_random_uuid(), gen_random_uuid(), {rule.Id}, {ticket.Id}, 'Applied', NULL, now() - make_interval(days => days)
                FROM unnest(ARRAY[89, 91, 400]) days
                """,
                Cancellation);
            // Used tokens reveal a stolen session until the day on which it would have ended anyway.
            return await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.refresh_tokens (id, user_id, token_hash, family_id, created_at, expires_at, family_expires_at, used_at)
                VALUES (gen_random_uuid(), {admin.Id}, {Hash(1)}, gen_random_uuid(), now() - interval '40 days', now() - interval '33 days', now() - interval '10 days', now()),
                    (gen_random_uuid(), {admin.Id}, {Hash(2)}, gen_random_uuid(), now() - interval '20 days', now() - interval '13 days', now() + interval '10 days', now())
                """,
                Cancellation);
        });
        // Three events, told 89, 91 and 400 days ago.
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            WITH events AS (
                INSERT INTO nexus.ticket_history (id, ticket_id, actor_id, action, is_internal, changes, occurred_at)
                SELECT gen_random_uuid(), {ticket.Id}, NULL, 'CommentAdded', false, '[]', now() - make_interval(days => days)
                FROM unnest(ARRAY[89, 91, 400]) days RETURNING id, occurred_at)
            INSERT INTO nexus.notifications (id, user_id, event_id, ticket_id, kind, is_internal, created_at)
            SELECT gen_random_uuid(), {admin.Id}, id, {ticket.Id}, 'Commented', false, occurred_at FROM events
            """,
            Cancellation));
        var kept = await CountKeptAsync();

        await factory.RunAsync<CleanupJob>(job => job.RunAsync(Cancellation));

        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(
                ["delivered lately", "given up", "waiting"],
                await db.OutboxMessages.Where(m => !m.Type.StartsWith("ticket.")).Select(m => m.Type).Distinct().OrderBy(t => t).ToListAsync(Cancellation));
            Assert.Equal(["current-key"], await db.IdempotencyRecords.Where(r => r.Key.EndsWith("-key")).Select(r => r.Key).ToListAsync(Cancellation));
            Assert.Equal(1, await db.Notifications.CountAsync(n => n.UserId == admin.Id && n.Kind == NotificationKind.Commented, Cancellation));
            Assert.Equal(2, await db.WorkflowExecutions.CountAsync(e => e.RuleId == rule.Id, Cancellation));
            Assert.Equal(
                [Hash(2)],
                await db.RefreshTokens.Where(t => t.UserId == admin.Id && t.UsedAt != null).Select(t => t.TokenHash).ToListAsync(Cancellation));
            return true;
        });
        Assert.Equal(kept, await CountKeptAsync());
    }

    /// <summary>The page of a rule shows its last run, however long ago that was.</summary>
    [Fact]
    public async Task The_last_run_of_a_rule_stays()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var rule = await admin.AddRuleAsync("Seldom", new { departmentId = world.Hr.Id, setPriority = "High" });
        await admin.OpenAsync(world.Hr);
        await factory.RunJobsAsync();
        await factory.WithDbAsync(db => db.WorkflowExecutions.Where(e => e.RuleId == rule.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.OccurredAt, DateTimeOffset.UtcNow.AddYears(-1)), Cancellation));

        await factory.RunAsync<CleanupJob>(job => job.RunAsync(Cancellation));

        Assert.Equal(1, await factory.WithDbAsync(db => db.WorkflowExecutions.CountAsync(e => e.RuleId == rule.Id, Cancellation)));
    }

    [Fact]
    public async Task Several_instances_share_a_large_backlog_in_small_batches()
    {
        const int count = (CleanupJob.BatchSize * 7) + 10;
        await factory.WithDbAsync(db => AddMessagesAsync(db, 30, "backlog", count));
        await using var one = factory.WithWebHostBuilder(_ => { });
        await using var two = factory.WithWebHostBuilder(_ => { });
        _ = (one.Services, two.Services);

        Assert.True(await one.RunAsync<CleanupJob>(job => job.RunAsync(Cancellation)));
        Assert.Equal(count - CleanupJob.BatchSize, await BacklogAsync());

        await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(
            async () =>
            {
                while (await (i % 2 == 0 ? one : two).RunAsync<CleanupJob>(job => job.RunAsync(Cancellation)))
                {
                }
            },
            Cancellation)));

        // Instances pass over each other's rows, so what is left at the end belongs to the next pass.
        await one.RunAsync<CleanupJob>(job => job.RunAsync(Cancellation));
        Assert.Equal(0, await BacklogAsync());
    }

    private static byte[] Hash(byte value) => [.. Enumerable.Repeat(value, 32)];

    private static Task<int> AddMessagesAsync(NexusDbContext db, int daysAgo, string type, int count = 1) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nexus.outbox_messages (id, type, payload, occurred_at, attempts, next_attempt_at, processed_at)
            SELECT gen_random_uuid(), {type}, {"{}"}::jsonb, at, 0, at, at
            FROM (SELECT now() - make_interval(days => {daysAgo}) AS at FROM generate_series(1, {count})) x
            """,
            Cancellation);

    private Task<int> BacklogAsync() => factory.WithDbAsync(db => db.OutboxMessages.CountAsync(m => m.Type == "backlog", Cancellation));

    private Task<(int History, int Audit, int Tickets)> CountKeptAsync() => factory.WithDbAsync(async db => (
        await db.TicketHistory.CountAsync(Cancellation), await db.AuditLog.CountAsync(Cancellation), await db.Tickets.CountAsync(Cancellation)));
}
