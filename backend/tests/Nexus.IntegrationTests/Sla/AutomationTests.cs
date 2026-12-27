using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nexus.Application.Common;
using Nexus.Application.Features.Automation;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;
using Npgsql;

namespace Nexus.IntegrationTests.Sla;

/// <summary>A database of its own. The background jobs work on everything they find, so they would disturb other tests.</summary>
public sealed class JobsDatabase : IAsyncLifetime
{
    public NexusApiFactory Host { get; } = new();

    public ValueTask InitializeAsync() => Host.InitializeAsync();

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

public sealed class AutomationTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The example of section 11 of the specification, with the jobs of two running instances.</summary>
    [Fact]
    public async Task A_critical_it_ticket_goes_to_the_escalation_team_by_itself()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        await world.AddExampleRuleAsync(admin);
        await using var one = factory.WithJobs();
        await using var two = factory.WithJobs();

        var critical = await requester.OpenCriticalAsync(world.It);
        var medium = await requester.OpenAsync(world.It);
        var elsewhere = await requester.OpenCriticalAsync(world.Hr);
        await SlaWorld.EventuallyAsync(
            async () => (await admin.ReadAsync(critical.Id)).Team?.Id == world.Network.Id && await PendingAsync() == 0, "the team");

        Assert.Equal(2, (await admin.ReadAsync(critical.Id)).Version);
        Assert.Null((await admin.ReadAsync(medium.Id)).Team);
        Assert.Null((await admin.ReadAsync(elsewhere.Id)).Team);

        // Raising the priority later counts as well.
        await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{medium.Id}", new { version = 1, priority = "Critical" });
        await SlaWorld.EventuallyAsync(
            async () => (await admin.ReadAsync(medium.Id)).Team?.Id == world.Network.Id, "the team after a change");

        var history = await admin.HistoryAsync(critical.Id);
        Assert.Equal(
            [(TicketAction.AssignmentChanged, null, false), (TicketAction.Created, requester.Id, false), (TicketAction.RuleApplied, null, true)],
            history.Select(h => (h.Action, h.Actor?.Id, h.IsInternal)).OrderBy(h => h.Action.ToString()));
        Assert.Equal(new TicketChange("rule", null, "Critical IT tickets"), history.Single(h => h.Action == TicketAction.RuleApplied).Changes[0]);
    }

    [Fact]
    public async Task Two_instances_at_once_breach_escalate_and_run_rules_exactly_once()
    {
        const int count = 40;
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(world.It, 60, 240,
        [
            new { kind = "Resolution", trigger = "Breached", teamId = world.Desk.Id, priority = "Critical" },
            new { kind = "FirstResponse", trigger = "Approaching", priority = "High" },
        ]);
        await admin.AddRuleAsync("Hardware first", new { departmentId = world.It.Id, teamId = world.Network.Id });
        var tickets = new List<Guid>();

        for (var i = 0; i < count; i++)
        {
            var ticket = await admin.OpenAsync(world.It);
            tickets.Add(ticket.Id);
            // Half have missed everything, half are close to the first response.
            await world.AgeAsync(ticket.Id, TimeSpan.FromMinutes(i % 2 == 0 ? 300 : 50));
        }

        await using var one = factory.WithJobs();
        await using var two = factory.WithJobs();
        // Their own workers, and ten more on each that all start at the same moment.
        var work = Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => (i % 2 == 0 ? one : two).RunJobsAsync(), Cancellation)));

        // Whoever looks in the meantime finds each event either waiting or carried out, never neither or both.
        do
        {
            Assert.Empty(await HalfDoneAsync(tickets));
        }
        while (!work.IsCompleted);

        await work;
        await SlaWorld.EventuallyAsync(async () => await PendingAsync() == 0, "all events");
        Assert.Empty(await HalfDoneAsync(tickets));

        await factory.WithDbAsync(async db =>
        {
            var executions = await db.WorkflowExecutions.Where(e => tickets.Contains(e.TicketId)).ToListAsync(Cancellation);
            Assert.Equal(tickets.Order(), executions.Select(e => e.TicketId).Order());
            Assert.All(executions, e => Assert.Equal(WorkflowOutcome.Applied, e.Outcome));

            foreach (var (id, isLate) in tickets.Select((id, i) => (id, i % 2 == 0)))
            {
                var history = await db.TicketHistory.Where(h => h.TicketId == id).ToListAsync(Cancellation);
                Assert.Equal(isLate ? 2 : 0, history.Count(h => h.Action == TicketAction.SlaBreached));
                Assert.Equal(isLate ? 0 : 1, history.Count(h => h.Action == TicketAction.SlaApproaching));
                Assert.Equal(1, history.Count(h => h.Action == TicketAction.Escalated));
                Assert.Equal(1, history.Count(h => h.Action == TicketAction.RuleApplied));
                Assert.Equal(1, history.Count(h => h.Action == TicketAction.PriorityChanged));
                Assert.Equal(0, history.Count(h => h.Action == TicketAction.AutomationFailed));

                // One message for each entry, for whoever sends the notifications.
                var payload = $$"""{"ticketId":"{{id}}"}""";
                Assert.Equal(
                    history.Count,
                    await db.OutboxMessages.CountAsync(m => EF.Functions.JsonContains(m.Payload, payload), Cancellation));
                Assert.Equal(
                    isLate ? TicketPriority.Critical : TicketPriority.High,
                    await db.Tickets.Where(t => t.Id == id).Select(t => t.Priority).SingleAsync(Cancellation));
            }

            return true;
        });

        // Another pass finds nothing.
        var entries = await factory.WithDbAsync(db => db.TicketHistory.CountAsync(h => tickets.Contains(h.TicketId), Cancellation));
        await factory.RunJobsAsync();
        Assert.Equal(entries, await factory.WithDbAsync(db => db.TicketHistory.CountAsync(h => tickets.Contains(h.TicketId), Cancellation)));
    }

    /// <summary>
    /// About these tests, not about NEXUS. An instance that is left running goes on working in the database
    /// of the class, and the tests after it then find tickets half way through somebody else's transaction.
    /// </summary>
    [Fact]
    public async Task An_instance_that_many_threads_use_first_is_still_only_one()
    {
        var starts = new Starts();

        await using (var host = factory.WithJobs(services => services.AddSingleton<IHostedService>(_ => new Counted(starts))))
        {
            await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => host.Services, Cancellation)));
        }

        Assert.Equal((1, 0), (starts.Total, starts.Running));
    }

    /// <summary>The claim is the row lock of an open transaction. It ends with the connection.</summary>
    [Fact]
    public async Task What_an_instance_had_claimed_when_it_died_is_done_once_by_another()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.AddExampleRuleAsync(admin);
        await admin.AddPolicyAsync(world.It);
        var ticket = await admin.OpenCriticalAsync(world.It);
        await world.AgeAsync(ticket.Id, TimeSpan.FromHours(5));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NexusDbContext>();
            var sql = scope.ServiceProvider.GetRequiredService<IAutomationSql>();
            var queue = scope.ServiceProvider.GetRequiredService<IQueueSql>();
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(Cancellation);
                var now = DateTimeOffset.UtcNow;
                var due = await sql.ClaimDueAsync(now, 50, Cancellation);
                var claimed = await queue.ClaimAsync<AutomationEvent>(now, Cancellation);
                Assert.Equal(2, due.Count);
                Assert.Equal(ticket.Id, claimed!.TicketId);

                // It got as far as writing, but not to the commit.
                Assert.All(due, target => Assert.True(target.BreachIfDue(now)));
                db.AutomationEvents.Remove(claimed);
                await db.SaveChangesAsync(Cancellation);
                var process = await db.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync(Cancellation);

                // Another instance passes by without waiting and without touching any of it.
                await factory.RunJobsAsync().WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
                Assert.Equal(1, (await admin.ReadAsync(ticket.Id)).Version);
                Assert.Single(await admin.HistoryAsync(ticket.Id));

                await ExecuteAsync($"SELECT pg_terminate_backend({process})");
                await Assert.ThrowsAnyAsync<Exception>(() => transaction.CommitAsync(Cancellation));
            });
        }

        await factory.RunJobsAsync();
        await factory.RunJobsAsync();

        var history = await admin.HistoryAsync(ticket.Id);
        Assert.Equal(2, history.Count(h => h.Action == TicketAction.SlaBreached));
        Assert.Equal(1, history.Count(h => h.Action == TicketAction.RuleApplied));
        Assert.Equal(world.Network.Id, (await admin.ReadAsync(ticket.Id)).Team?.Id);
        Assert.Equal(0, await PendingAsync());
    }

    [Fact]
    public async Task A_person_who_saves_first_wins_and_the_rule_runs_on_what_they_saved()
    {
        var meanwhile = new Meanwhile();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.ConfigureDbContext<NexusDbContext>(options => options.AddInterceptors(meanwhile))));
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.AddExampleRuleAsync(admin);
        var ticket = await admin.OpenCriticalAsync(world.It);

        // The job has loaded the ticket and is about to save it.
        meanwhile.Do = () => admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { version = 1, subject = "Everything is still down" });
        await host.RunJobsAsync();

        var saved = await admin.ReadAsync(ticket.Id);
        Assert.Equal(("Everything is still down", 2, null), (saved.Subject, saved.Version, saved.Team));
        var waiting = await factory.WithDbAsync(db => db.AutomationEvents.SingleAsync(e => e.TicketId == ticket.Id, Cancellation));
        Assert.Equal((1, null), (waiting.Attempts, waiting.FailedAt));

        await HurryAsync();
        await host.RunJobsAsync();
        saved = await admin.ReadAsync(ticket.Id);
        Assert.Equal(("Everything is still down", 3, world.Network.Id), (saved.Subject, saved.Version, saved.Team?.Id));

        // The other way round, the person is told that the ticket has changed, as after any colleague.
        var problem = await admin.Browser.RefusedAsync(
            HttpStatusCode.Conflict, HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { version = 2, subject = "Too late" });
        Assert.Equal("concurrency.conflict", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Noticing_a_deadline_does_not_disturb_anybody_who_is_editing()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(world.It);
        var ticket = await admin.OpenAsync(world.It);
        await world.AgeAsync(ticket.Id, TimeSpan.FromHours(5));
        await factory.RunJobsAsync();

        var after = await admin.ReadAsync(ticket.Id);
        Assert.Equal((ticket.Version, ticket.UpdatedAt), (after.Version, after.UpdatedAt));
        Assert.All(after.Sla!, t => Assert.True(t.IsMissed));
        Assert.Equal(2, (await admin.HistoryAsync(ticket.Id)).Count(h => h.Action == TicketAction.SlaBreached));

        await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { ticket.Version, subject = "Edited all along" });
    }

    [Fact]
    public async Task Rules_do_not_start_each_other_and_a_later_one_has_the_last_word()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddRuleAsync("Down", new { departmentId = world.It.Id, priorities = new[] { "Critical" }, setPriority = "High", position = 1 });
        await admin.AddRuleAsync("Up", new { departmentId = world.It.Id, priorities = new[] { "High" }, setPriority = "Critical", position = 2 });
        await admin.AddRuleAsync("Off", new { departmentId = world.It.Id, setPriority = "Low", position = 3, isActive = false });
        await admin.AddRuleAsync("First team", new { departmentId = world.It.Id, teamId = world.Desk.Id, position = 4 });
        await admin.AddRuleAsync("Second team", new { departmentId = world.It.Id, teamId = world.Network.Id, position = 5 });

        var ticket = await admin.OpenCriticalAsync(world.It);
        await factory.RunJobsAsync();
        await factory.RunJobsAsync();

        ticket = await admin.ReadAsync(ticket.Id);
        Assert.Equal((TicketPriority.High, world.Network.Id), (ticket.Priority, ticket.Team!.Id));
        Assert.Equal(
            ["Down", "First team", "Second team"],
            (await admin.HistoryAsync(ticket.Id)).Where(h => h.Action == TicketAction.RuleApplied).Select(h => h.Changes[0].To).Order());

        // Somebody moves it on. An edit that leaves the conditions as they are does not pull it back.
        ticket = await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/assign", new { ticket.Version, departmentId = world.It.Id, teamId = world.Desk.Id });
        ticket = await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { ticket.Version, categoryId = world.Hardware.Id });
        await factory.RunJobsAsync();
        Assert.Equal(world.Desk.Id, (await admin.ReadAsync(ticket.Id)).Team!.Id);
    }

    [Fact]
    public async Task A_rule_whose_team_or_person_is_gone_fails_visibly_and_blocks_nothing()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);
        var teamRule = await admin.AddRuleAsync(
            "To the network", new { departmentId = world.It.Id, teamId = world.Network.Id, setPriority = "High" });
        var personRule = await admin.AddRuleAsync(
            "To the agent", new { departmentId = world.It.Id, teamId = world.Desk.Id, assigneeId = agent.Id });
        var categoryRule = await admin.AddRuleAsync(
            "Hardware", new { categoryId = world.Hardware.Id, setPriority = "Low" });
        await admin.AddPolicyAsync(world.It, 60, 240, [new { kind = "Resolution", trigger = "Breached", teamId = world.Network.Id }]);
        await factory.WithDbAsync(async db =>
        {
            await db.Teams.Where(t => t.Id == world.Network.Id).ExecuteUpdateAsync(u => u.SetProperty(t => t.IsActive, false), Cancellation);
            await db.Users.Where(u => u.Id == agent.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false), Cancellation);
            return await db.TicketCategories.Where(c => c.Id == world.Hardware.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(c => c.IsActive, false), Cancellation);
        });

        var ticket = await requester.OpenAsync(world.It);
        await world.AgeAsync(ticket.Id, TimeSpan.FromHours(5));
        await factory.RunJobsAsync();

        // Neither the team nor the priority: a rule does all of its work or none.
        var after = await admin.ReadAsync(ticket.Id);
        Assert.Equal((1, TicketPriority.Medium, null, null), (after.Version, after.Priority, after.Team, after.Assignee));
        var failures = (await admin.HistoryAsync(ticket.Id)).FindAll(h => h.Action == TicketAction.AutomationFailed);
        Assert.Equal(3, failures.Count);
        Assert.All(failures, f => Assert.True(f.IsInternal));

        var rules = (await admin.Browser.GetAsync<PagedResult<WorkflowRuleItem>>("/api/v1/workflow-rules?sort=name")).Items;
        Assert.Equal(
            [
                "The category \"Hardware\" is no longer active.",
                $"{agent.Name} can no longer be given tickets of the team \"Service Desk\".",
                "The team \"Network\" is no longer active.",
            ],
            rules.Select(r => r.Problem));
        Assert.Equal([null, WorkflowOutcome.Failed, WorkflowOutcome.Failed], rules.Select(r => r.LastRun?.Outcome));
        var run = Assert.Single((await admin.Browser.GetAsync<PagedResult<WorkflowExecutionItem>>(
            $"/api/v1/workflow-rules/{teamRule.Id}/executions")).Items);
        Assert.Equal((ticket.Number, "The team \"Network\" is no longer active."), (run.Ticket!.Number, run.Detail));
        Assert.Equal([categoryRule.Id, personRule.Id, teamRule.Id], rules.Select(r => r.Id));

        // The requester learns nothing about any of it.
        Assert.Equal([TicketAction.Created], (await requester.HistoryAsync(ticket.Id)).Select(h => h.Action));
    }

    [Fact]
    public async Task Escalations_run_for_the_target_that_is_still_open_and_only_raise_the_priority()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddPolicyAsync(world.It, 60, 240,
        [
            new { kind = "FirstResponse", trigger = "Breached", priority = "High" },
            new { kind = "Resolution", trigger = "Breached", teamId = world.Desk.Id },
        ]);
        var medium = await admin.OpenAsync(world.It);
        var critical = await admin.OpenCriticalAsync(world.It);
        var resolved = await admin.OpenAsync(world.It);

        foreach (var ticket in new[] { medium, critical, resolved })
        {
            await world.AgeAsync(ticket.Id, TimeSpan.FromMinutes(70));
        }

        // Noticed, but finished before the escalation came to it.
        await factory.RunAsync<SlaMonitor>(job => job.RunAsync(Cancellation));
        await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{resolved.Id}/status", new { version = 1, status = "Resolved" });
        await factory.RunJobsAsync();

        Assert.Equal(TicketPriority.High, (await admin.ReadAsync(medium.Id)).Priority);
        Assert.Equal((TicketPriority.Critical, 1), ((await admin.ReadAsync(critical.Id)).Priority, (await admin.ReadAsync(critical.Id)).Version));
        Assert.Equal(TicketPriority.Medium, (await admin.ReadAsync(resolved.Id)).Priority);
        Assert.Null((await admin.ReadAsync(medium.Id)).Team);

        await world.AgeAsync(medium.Id, TimeSpan.FromMinutes(200));
        await factory.RunJobsAsync();
        Assert.Equal(world.Desk.Id, (await admin.ReadAsync(medium.Id)).Team!.Id);
    }

    [Fact]
    public async Task Rules_and_policies_stay_inside_their_organisation()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var other = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var stranger = await other.AddAsync(Roles.Admin);
        await admin.AddRuleAsync("Everything", new { priorities = new[] { "Medium" }, setPriority = "Low" });
        await admin.AddPolicyAsync();

        var ticket = await stranger.OpenAsync(other.It);
        await factory.RunJobsAsync();

        ticket = await stranger.ReadAsync(ticket.Id);
        Assert.Equal((TicketPriority.Medium, 0), (ticket.Priority, ticket.Sla!.Count));
    }

    [Fact]
    public async Task An_event_that_keeps_failing_is_put_aside_and_does_not_hold_up_the_others()
    {
        var fault = new FailingRules();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.ConfigureDbContext<NexusDbContext>(options => options.AddInterceptors(fault))));
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.AddExampleRuleAsync(admin);
        var broken = await admin.OpenCriticalAsync(world.It);
        fault.TicketId = broken.Id;
        await host.RunJobsAsync();
        var healthy = await admin.OpenCriticalAsync(world.It);
        await host.RunJobsAsync();
        Assert.Equal(world.Network.Id, (await admin.ReadAsync(healthy.Id)).Team!.Id);

        for (var i = 0; i < AutomationEvent.MaxAttempts; i++)
        {
            await HurryAsync();
            await host.RunJobsAsync();
        }

        var waiting = await factory.WithDbAsync(db => db.AutomationEvents.SingleAsync(e => e.TicketId == broken.Id, Cancellation));
        Assert.Equal(AutomationEvent.MaxAttempts, waiting.Attempts);
        Assert.NotNull(waiting.FailedAt);
        Assert.Null((await admin.ReadAsync(broken.Id)).Team);
        Assert.Equal(1, (await admin.HistoryAsync(broken.Id)).Count(h => h.Action == TicketAction.AutomationFailed));
        await factory.WithDbAsync(db => db.AutomationEvents.Where(e => e.Id == waiting.Id).ExecuteDeleteAsync(Cancellation));
    }

    [Fact]
    public async Task The_jobs_outlive_a_database_outage_and_stop_promptly()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.AddExampleRuleAsync(admin);
        var host = factory.WithJobs();
        var name = new NpgsqlConnectionStringBuilder(factory.DatabaseConnectionString).Database;

        await ExecuteAsync($"ALTER DATABASE \"{name}\" ALLOW_CONNECTIONS false", "postgres");
        await ExecuteAsync($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{name}'", "postgres");
        await Task.Delay(TimeSpan.FromSeconds(3), Cancellation);
        await ExecuteAsync($"ALTER DATABASE \"{name}\" ALLOW_CONNECTIONS true", "postgres");

        var ticket = await admin.OpenCriticalAsync(world.It);
        await SlaWorld.EventuallyAsync(
            async () => (await admin.ReadAsync(ticket.Id)).Team?.Id == world.Network.Id, "the jobs after the outage");

        await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        await admin.OpenCriticalAsync(world.It);
        await Task.Delay(TimeSpan.FromSeconds(2), Cancellation);
        Assert.Equal(1, await PendingAsync());
        await factory.RunJobsAsync();
    }

    /// <summary>
    /// Tickets whose event is gone without its effect, or the other way round, and those with a missed
    /// target that nothing was written about. One statement, so it sees one moment.
    /// </summary>
    private Task<List<Guid>> HalfDoneAsync(IReadOnlyCollection<Guid> tickets) => factory.WithDbAsync(db => db.Database
        .SqlQuery<Guid>(
            $"""
            SELECT t.id AS "Value" FROM unnest({tickets.ToArray()}) t(id)
            WHERE EXISTS (SELECT 1 FROM nexus.automation_events e WHERE e.ticket_id = t.id AND e.kind = 'TicketChanged')
                    = EXISTS (SELECT 1 FROM nexus.workflow_executions x WHERE x.ticket_id = t.id)
                OR (SELECT count(*) FROM nexus.sla_tracking s WHERE s.ticket_id = t.id AND s.breached_at IS NOT NULL)
                    <> (SELECT count(*) FROM nexus.ticket_history h WHERE h.ticket_id = t.id AND h.action = 'SlaBreached')
            """)
        .ToListAsync(Cancellation));

    private Task<int> PendingAsync() => factory.WithDbAsync(db => db.AutomationEvents.CountAsync(Cancellation));

    /// <summary>Skips the wait before the next attempt.</summary>
    private Task<int> HurryAsync() => factory.WithDbAsync(db => db.AutomationEvents
        .ExecuteUpdateAsync(u => u.SetProperty(e => e.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Cancellation));

    private async Task ExecuteAsync(string sql, string? database = null)
    {
        var target = new NpgsqlConnectionStringBuilder(factory.DatabaseConnectionString) { Pooling = false };
        target.Database = database ?? target.Database;
        await using var connection = new NpgsqlConnection(target.ConnectionString);
        await connection.OpenAsync(Cancellation);
#pragma warning disable CA2100 // Written by this class; nothing in it comes from outside.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private sealed class Starts
    {
        public int Total;
        public int Running;
    }

    private sealed class Counted(Starts starts) : IHostedService
    {
        private int isStopped;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref starts.Total);
            Interlocked.Increment(ref starts.Running);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            // The factory stops its host, and the host stops itself again when it is disposed of.
            if (Interlocked.Exchange(ref isStopped, 1) == 0)
            {
                Interlocked.Decrement(ref starts.Running);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Lets somebody else act once between loading a ticket and saving it.</summary>
    private sealed class Meanwhile : SaveChangesInterceptor
    {
        public Func<Task>? Do { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Do is { } act && eventData.Context!.ChangeTracker.Entries<Ticket>().Any(e => e.State == EntityState.Modified))
            {
                Do = null;
                await act();
            }

            return result;
        }
    }

    private sealed class FailingRules : SaveChangesInterceptor
    {
        public Guid TicketId { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<WorkflowExecution>().Any(e => e.Entity.TicketId == TicketId)
                ? throw new InvalidOperationException("Injected by a test.")
                : ValueTask.FromResult(result);
    }
}
