using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Messaging;
using Nexus.Application.Features.Operations;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Operations;

public sealed class OutboxTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_dispatchers_at_once_deliver_every_message_once()
    {
        var heard = new Listener();
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        // The other tests of this class share the database, and may have been here first.
        var earlier = await factory.WithDbAsync(db => db.OutboxMessages.Select(m => m.Id).ToListAsync(Cancellation));
        await factory.DeliverAsync();

        for (var i = 0; i < 30; i++)
        {
            var ticket = await admin.OpenAsync(world.It);
            await admin.SayAsync(ticket.Id, "A note.", isInternal: true);
        }

        await using var one = factory.WithJobs(heard.Join);
        await using var two = factory.WithJobs(heard.Join);
        // Their own workers, and more on each that start at the same moment.
        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(() => (i % 2 == 0 ? one : two).DeliverAsync(), Cancellation)));
        await SlaWorld.EventuallyAsync(async () => await WaitingAsync() == 0, "all messages");

        var (history, messages, audit) = await factory.WithDbAsync(async db => (
            await db.TicketHistory
                .Where(h => db.Tickets.Any(t => t.Id == h.TicketId && t.OrganizationId == world.Organization.Id))
                .Select(h => h.Id).ToListAsync(Cancellation),
            await db.OutboxMessages.Where(m => !earlier.Contains(m.Id)).ToListAsync(Cancellation),
            await db.AuditLog
                .Where(a => a.EntityType == AuditEntities.Ticket && a.OrganizationId == world.Organization.Id)
                .Select(a => a.Id).ToListAsync(Cancellation)));
        Assert.All(messages, m => Assert.Equal((0, null), (m.Attempts, m.LastError)));
        Assert.Equal(history.Order(), audit.Order());
        Assert.Equal(messages.Select(m => m.Id).Order(), heard.Messages.Select(m => m.Id).Order());
    }

    /// <summary>
    /// The connection dies after the consumers have done their work and before the commit. What they wrote to
    /// the database is gone with it and is written once by the next attempt. What left the database, such as
    /// an email, happens again, and carries the identifier by which that can be noticed.
    /// </summary>
    [Fact]
    public async Task A_crash_between_the_work_and_its_acknowledgement_repeats_the_message_and_not_its_effect()
    {
        var heard = new Listener();
        using var process = new CancellationTokenSource();
        var crash = new CrashBeforeCommit(factory, process);
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            heard.Join(services);
            services.ConfigureDbContext<NexusDbContext>(options => options.AddInterceptors(crash));
        }));
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await factory.DeliverAsync();
        var ticket = await admin.OpenAsync(world.It);

        crash.IsArmed = true;
        await Assert.ThrowsAnyAsync<Exception>(() =>
            host.RunAsync<OutboxDispatcher>(job => job.RunNextAsync(process.Token)));

        Assert.False(crash.IsArmed);
        var message = await FindAsync(Assert.Single(heard.Messages).Id);
        Assert.Equal((0, null), (message.Attempts, message.ProcessedAt));
        Assert.Empty(await AuditOfAsync(ticket.Id));

        await host.DeliverAsync();

        Assert.Equal(2, heard.Messages.Count);
        Assert.Single(heard.Messages.Select(m => m.Id).Distinct());
        Assert.Equal(0, await WaitingAsync());
        Assert.Single(await AuditOfAsync(ticket.Id));
    }

    [Fact]
    public async Task A_poisoned_message_is_put_aside_holds_up_nobody_and_can_be_tried_again()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var poisoned = OutboxMessage.Create(
            TicketEvent.TypeOf(Domain.Enums.TicketAction.Created), """{"ticketId":"not an identifier"}""", DateTimeOffset.UtcNow.AddMinutes(-1));
        await factory.WithDbAsync(db =>
        {
            db.OutboxMessages.Add(poisoned);
            return db.SaveChangesAsync(Cancellation);
        });
        var ticket = await admin.OpenAsync(world.It);

        await factory.DeliverAsync();
        Assert.Single(await AuditOfAsync(ticket.Id));
        var waiting = await FindAsync(poisoned.Id);
        Assert.Equal((1, null, null, "JsonException"), (waiting.Attempts, waiting.FailedAt, waiting.ProcessedAt, waiting.LastError));
        Assert.InRange(waiting.NextAttemptAt - DateTimeOffset.UtcNow, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10));

        await ExhaustAsync(poisoned.Id);
        waiting = await FindAsync(poisoned.Id);
        Assert.Equal((QueuedWork.MaxAttempts, null), (waiting.Attempts, waiting.ProcessedAt));
        Assert.NotNull(waiting.FailedAt);

        // An administrator sees it, and trying again changes nothing as long as the reason is there.
        var failed = Assert.Single((await FailedAsync(admin)).Items, f => f.Id == poisoned.Id);
        Assert.Equal(("OutboxMessage", "ticket.created", null, "JsonException"), (failed.Queue, failed.Type, failed.Ticket, failed.LastError));
        Assert.Equal(1, (await RetryAsync(admin, poisoned.Id)).Retried);
        Assert.Equal(0, (await RetryAsync(admin, poisoned.Id)).Retried);
        Assert.DoesNotContain((await FailedAsync(admin)).Items, f => f.Id == poisoned.Id);
        await factory.DeliverAsync();
        Assert.Equal(1, (await FindAsync(poisoned.Id)).Attempts);
        await ExhaustAsync(poisoned.Id);

        // With the reason gone it goes through.
        var history = await factory.WithDbAsync(db => db.TicketHistory.Where(h => h.TicketId == ticket.Id).Select(h => h.Id).SingleAsync(Cancellation));
        var payload = $$"""{"ticketId":"{{ticket.Id}}","historyId":"{{history}}","isInternal":false}""";
        await factory.WithDbAsync(db => db.OutboxMessages.Where(m => m.Id == poisoned.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.Payload, payload), Cancellation));
        Assert.Equal(1, (await RetryAsync(admin, poisoned.Id)).Retried);
        await factory.DeliverAsync();
        Assert.NotNull((await FindAsync(poisoned.Id)).ProcessedAt);

        var log = await admin.Browser.GetAsync<PagedResult<AuditLogItem>>("/api/v1/admin/audit-log?action=failed_work.retried");
        Assert.Equal(2, log.Items.Count);
        Assert.All(log.Items, i => Assert.Equal((admin.Id, poisoned.Id, "OutboxMessage ticket.created"), (i.Actor!.Id, i.EntityId, i.EntityName)));
    }

    [Fact]
    public async Task A_message_that_nobody_handles_is_never_called_delivered()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var unknown = OutboxMessage.Create("invoice.sent", "{}", DateTimeOffset.UtcNow.AddMinutes(-1));
        await factory.WithDbAsync(db =>
        {
            db.OutboxMessages.Add(unknown);
            return db.SaveChangesAsync(Cancellation);
        });

        await ExhaustAsync(unknown.Id);

        var message = await FindAsync(unknown.Id);
        Assert.Null(message.ProcessedAt);
        Assert.NotNull(message.FailedAt);
        Assert.Equal(nameof(NoConsumerException), Assert.Single((await FailedAsync(admin)).Items, f => f.Id == unknown.Id).LastError);
    }

    [Fact]
    public async Task Consumers_learn_whether_an_event_is_internal_and_when_nexus_itself_acted()
    {
        var heard = new Listener();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(heard.Join));
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.AddExampleRuleAsync(admin);
        await factory.DeliverAsync();
        var ticket = await admin.OpenCriticalAsync(world.It);
        await admin.SayAsync(ticket.Id, "Do not tell them.", isInternal: true);
        await factory.RunJobsAsync();

        await host.DeliverAsync();

        var events = heard.Messages.Select(m => (m.Type, Event: TicketEvent.Read(m))).ToList();
        Assert.All(events, e => Assert.Equal(ticket.Id, e.Event.TicketId));
        Assert.Equal(
            [
                ("ticket.assignment_changed", null, false),
                ("ticket.comment_added", admin.Id, true),
                ("ticket.created", admin.Id, false),
                ("ticket.rule_applied", null, true),
            ],
            events.Select(e => (e.Type, e.Event.ActorId, e.Event.IsInternal)).OrderBy(e => e.Type, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Failed_work_is_for_administrators_and_stays_in_its_organisation()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var other = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var manager = await world.AddAsync(Roles.Manager, world.Desk);
        var stranger = await other.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);
        await factory.WithDbAsync(db => db.AutomationEvents.Where(e => e.TicketId == ticket.Id).ExecuteUpdateAsync(
            u => u.SetProperty(e => e.Attempts, 8).SetProperty(e => e.FailedAt, DateTimeOffset.UtcNow), Cancellation));
        var id = await factory.WithDbAsync(db => db.AutomationEvents.Where(e => e.TicketId == ticket.Id).Select(e => e.Id).SingleAsync(Cancellation));

        var failed = Assert.Single((await FailedAsync(admin)).Items, f => f.Id == id);
        Assert.Equal(("AutomationEvent", "TicketChanged", ticket.Number), (failed.Queue, failed.Type, failed.Ticket!.Number));
        Assert.DoesNotContain((await FailedAsync(stranger)).Items, f => f.Id == id);
        Assert.Equal(0, (await RetryAsync(stranger, id)).Retried);
        Assert.Equal(HttpStatusCode.Forbidden, await manager.Browser.StatusOfAsync("/api/v1/admin/failed-work"));
        await manager.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/v1/admin/failed-work/retry", new { ids = new[] { id } });
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, "/api/v1/admin/failed-work/retry", new { ids = Array.Empty<Guid>() });

        Assert.Equal(1, (await RetryAsync(admin, id)).Retried);
        await factory.RunJobsAsync();
        Assert.False(await factory.WithDbAsync(db => db.AutomationEvents.AnyAsync(e => e.Id == id, Cancellation)));
    }

    private static Task<PagedResult<FailedWorkItem>> FailedAsync(Person person) =>
        person.Browser.GetAsync<PagedResult<FailedWorkItem>>("/api/v1/admin/failed-work?pageSize=100");

    private static Task<RetryResult> RetryAsync(Person person, Guid id) =>
        person.Browser.SendAsync<RetryResult>(HttpMethod.Post, "/api/v1/admin/failed-work/retry", new { ids = new[] { id } });

    private Task<int> WaitingAsync() =>
        factory.WithDbAsync(db => db.OutboxMessages.CountAsync(m => m.ProcessedAt == null && m.FailedAt == null, Cancellation));

    private Task<OutboxMessage> FindAsync(Guid id) =>
        factory.WithDbAsync(db => db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id, Cancellation));

    private Task<List<AuditEntry>> AuditOfAsync(Guid ticketId) =>
        factory.WithDbAsync(db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == ticketId).ToListAsync(Cancellation));

    /// <summary>Lets a message fail until it is given up, without the waits in between.</summary>
    private async Task ExhaustAsync(Guid id)
    {
        for (var i = 0; i < QueuedWork.MaxAttempts && (await FindAsync(id)).FailedAt is null; i++)
        {
            await factory.WithDbAsync(db => db.OutboxMessages.Where(m => m.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Cancellation));
            await factory.DeliverAsync();
        }
    }

    /// <summary>Stands for a consumer whose effect is outside the database.</summary>
    private sealed class Listener : IOutboxConsumer
    {
        public ConcurrentQueue<OutboxMessage> Messages { get; } = [];

        public void Join(IServiceCollection services) => services.AddSingleton<IOutboxConsumer>(this);

        public bool WantsToHear(string type) => TicketEvent.IsTypeOf(type);

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Messages.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private sealed class CrashBeforeCommit(NexusApiFactory factory, CancellationTokenSource process) : DbTransactionInterceptor
    {
        public bool IsArmed { get; set; }

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (IsArmed)
            {
                IsArmed = false;
                await using var command = transaction.Connection!.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "SELECT pg_backend_pid()";
                var backend = (int)(await command.ExecuteScalarAsync(cancellationToken))!;
                // From outside, as when the machine is gone.
                await factory.WithDbAsync(db => db.Database.SqlQuery<bool>($"SELECT pg_terminate_backend({backend}) AS \"Value\"").SingleAsync(cancellationToken));
                // Nor does the process live to try again or to note the failure.
                await process.CancelAsync();
            }

            return result;
        }
    }
}
