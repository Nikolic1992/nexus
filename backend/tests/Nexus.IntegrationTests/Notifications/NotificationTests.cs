using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Messaging;
using Nexus.Application.Features.Notifications;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Administration;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Notifications;

public sealed class NotificationTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The examples of the specification, one after the other, for everybody they concern.</summary>
    [Fact]
    public async Task Everybody_hears_what_concerns_them_and_nobody_about_themselves()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var manager = await world.AddAsync(Roles.Manager, world.Desk);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var watcher = await world.AddAsync(Roles.Agent, world.Network);
        var bystander = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);

        var ticket = await requester.OpenAsync(world.It);
        await watcher.Browser.SendAsync(HttpMethod.Put, $"/api/v1/tickets/{ticket.Id}/watch");
        ticket = await SendAsync(manager, ticket, "assign", new { version = ticket.Version, teamId = world.Desk.Id, assigneeId = agent.Id });
        ticket = await manager.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { version = ticket.Version, priority = "High" });
        await requester.SayAsync(ticket.Id, "Any news?");
        await agent.SayAsync(ticket.Id, "Working on it.");
        await SendAsync(agent, ticket, "status", new { version = ticket.Version, status = "Resolved" });
        await factory.DeliverAsync();

        Assert.Equal([NotificationKind.Commented, NotificationKind.PriorityChanged, NotificationKind.Assigned], await KindsAsync(agent));
        Assert.Equal([NotificationKind.Resolved, NotificationKind.Commented, NotificationKind.PriorityChanged], await KindsAsync(requester));
        Assert.Equal(
            [NotificationKind.Resolved, NotificationKind.Commented, NotificationKind.Commented, NotificationKind.PriorityChanged],
            await KindsAsync(watcher));
        Assert.Empty(await KindsAsync(manager));
        Assert.Empty(await KindsAsync(bystander));

        var item = (await ListAsync(agent)).Items[1];
        Assert.Equal((ticket.Id, ticket.Number, ticket.Subject), (item.Ticket.Id, item.Ticket.Number, item.Ticket.Subject));
        Assert.Equal((manager.Id, false), (item.Actor!.Id, item.IsRead));
        Assert.Equal([new("priority", "Medium", "High")], item.Changes);
    }

    [Fact]
    public async Task An_internal_note_reaches_colleagues_and_never_the_requester()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Agent, world.Network);
        var stranger = await world.AddAsync(Roles.Agent, world.People);
        // Requests something from IT, where they do not work, and watches their ticket.
        var requester = await world.AddAsync(Roles.Agent, world.People);
        var ticket = await requester.OpenAsync(world.It);
        await requester.Browser.SendAsync(HttpMethod.Put, $"/api/v1/tickets/{ticket.Id}/watch");
        var path = $"/api/v1/tickets/{ticket.Id}/comments";

        // Neither can be named, and a public reply names nobody.
        foreach (var outsider in new[] { requester, stranger })
        {
            await agent.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, path,
                new { body = "Look at this", isInternal = true, mentions = new[] { outsider.Id } });
        }

        await agent.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, path, new { body = "Hello", mentions = new[] { colleague.Id } });
        await agent.Browser.SendAsync<TicketCommentItem>(HttpMethod.Post, path,
            new { body = "The password was reused, @Agent", isInternal = true, mentions = new[] { colleague.Id, agent.Id } });
        await factory.DeliverAsync();

        Assert.Equal([NotificationKind.Mentioned], await KindsAsync(colleague));
        Assert.Empty(await KindsAsync(agent));
        Assert.Empty(await KindsAsync(requester));
        Assert.Equal(0, await CountRowsAsync(requester));
        Assert.Equal(0, (await UnreadAsync(requester)).Count);
        Assert.Equal(
            [colleague.Id],
            (await agent.Browser.GetAsync<List<PersonReference>>($"/api/v1/tickets/{ticket.Id}/colleagues")).Select(p => p.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await requester.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}/colleagues"));
        Assert.Equal(HttpStatusCode.NotFound, await stranger.Browser.StatusOfAsync($"/api/v1/tickets/{ticket.Id}/colleagues"));
    }

    /// <summary>
    /// What somebody was allowed to hear yesterday can be none of their business today. Each way of losing
    /// access takes away the notification, its place in the list and its part in the count.
    /// </summary>
    [Theory]
    [InlineData("team")]
    [InlineData("role")]
    [InlineData("moved")]
    [InlineData("deleted")]
    public async Task An_old_notification_disappears_with_the_access_to_its_ticket(string loss)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await admin.OpenForAsync(world.It, agent, world.Desk);
        await factory.DeliverAsync();
        var before = Assert.Single((await ListAsync(agent)).Items);
        Assert.Equal(1, (await UnreadAsync(agent)).Count);

        switch (loss)
        {
            case "team":
                await admin.LeaveAsync(world.Desk, agent);
                break;
            case "role":
                await admin.ChangeUserAsync(agent.Id, Roles.Requester);
                break;
            case "moved":
                await SendAsync(admin, ticket, "assign", new { version = ticket.Version, departmentId = world.Hr.Id });
                break;
            default:
                await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{ticket.Id}?version={ticket.Version}");
                break;
        }

        var after = await ListAsync(agent);
        Assert.Equal((0, 0), (after.Items.Count, after.TotalCount));
        Assert.Equal(new UnreadCount(0, false), await UnreadAsync(agent));
        await agent.Browser.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"/api/v1/notifications/{before.Id}/read");
        Assert.Equal(1, await CountRowsAsync(agent));

        // And nothing new comes either.
        if (loss != "deleted")
        {
            await admin.SayAsync(ticket.Id, "Still open.");
            await factory.DeliverAsync();
            Assert.Equal(1, await CountRowsAsync(agent));
        }
    }

    /// <summary>The requester of a ticket keeps the public part when they stop working in its department.</summary>
    [Fact]
    public async Task Somebody_who_only_asked_keeps_public_news_and_loses_internal_ones()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        await admin.Browser.SendAsync<TicketCommentItem>(HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/comments",
            new { body = "Between us", isInternal = true, mentions = new[] { agent.Id } });
        await admin.SayAsync(ticket.Id, "We are looking into it.");
        await factory.DeliverAsync();
        Assert.Equal([NotificationKind.Commented, NotificationKind.Mentioned], await KindsAsync(agent));

        await admin.LeaveAsync(world.Desk, agent);

        Assert.Equal([NotificationKind.Commented], await KindsAsync(agent));
        Assert.Equal(1, (await UnreadAsync(agent)).Count);
    }

    /// <summary>
    /// A consumer that comes later fails, so the message goes to all of them again, eight times in the worst
    /// case. Even two dispatchers that somehow worked on the same event could not notify twice.
    /// </summary>
    [Fact]
    public async Task A_repeated_event_notifies_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var failing = new Failing();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddScoped<IOutboxConsumer>(_ => failing)));
        _ = host.Services;
        await factory.DeliverAsync();
        await admin.OpenForAsync(world.It, agent, world.Desk);

        await host.DeliverAsync();
        Assert.True(failing.Calls > 0);
        Assert.Equal(0, await CountRowsAsync(agent));

        // Delivered, and then once more, as after a crash that lost the mark.
        for (var i = 0; i < 3; i++)
        {
            await factory.WithDbAsync(db => db.OutboxMessages.ExecuteUpdateAsync(
                u => u.SetProperty(m => m.ProcessedAt, (DateTimeOffset?)null).SetProperty(m => m.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(-1)),
                Cancellation));
            await factory.DeliverAsync();
            Assert.Equal(1, await CountRowsAsync(agent));
        }

        var duplicate = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nexus.notifications (id, user_id, event_id, ticket_id, kind, is_internal, created_at)
            SELECT gen_random_uuid(), user_id, event_id, ticket_id, kind, is_internal, now() FROM nexus.notifications WHERE user_id = {agent.Id}
            """,
            Cancellation)));
        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
    }

    [Fact]
    public async Task Two_instances_deliver_each_notification_once()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);

        for (var i = 0; i < 20; i++)
        {
            await admin.OpenForAsync(world.It, agent, world.Desk);
        }

        await using var one = factory.WithJobs();
        await using var two = factory.WithJobs();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => (i % 2 == 0 ? one : two).DeliverAsync(), Cancellation)));
        await SlaWorld.EventuallyAsync(
            () => factory.WithDbAsync(async db => !await db.OutboxMessages.AnyAsync(m => m.ProcessedAt == null, Cancellation)), "all messages");

        Assert.Equal(20, await CountRowsAsync(agent));
    }

    [Fact]
    public async Task Deadlines_concern_only_the_staff_of_the_department()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Agent, world.Desk);
        var manager = await world.AddAsync(Roles.Manager, world.Network);
        var requester = await world.AddAsync(Roles.Requester);
        var stranger = await world.AddAsync(Roles.Manager, world.People);
        await admin.AddPolicyAsync(world.It, firstResponse: null, resolution: 100);
        var assigned = await requester.OpenAsync(world.It);
        await requester.Browser.SendAsync(HttpMethod.Put, $"/api/v1/tickets/{assigned.Id}/watch");
        await SendAsync(admin, assigned, "assign", new { version = assigned.Version, teamId = world.Desk.Id, assigneeId = agent.Id });
        var ofTeam = await requester.OpenAsync(world.It);
        await SendAsync(admin, ofTeam, "assign", new { version = ofTeam.Version, teamId = world.Desk.Id });
        var ofNobody = await requester.OpenAsync(world.It);
        await factory.DeliverAsync();
        await factory.WithDbAsync(db => db.Notifications.ExecuteDeleteAsync(Cancellation));

        await world.AgeAsync(assigned.Id, TimeSpan.FromMinutes(85));
        await factory.RunJobsAsync();
        await factory.DeliverAsync();
        Assert.Equal([NotificationKind.SlaApproaching], await KindsAsync(agent));
        var warning = (await ListAsync(agent)).Items[0];
        Assert.Null(warning.Actor);
        Assert.Contains(new TicketChange("target", null, "Resolution"), warning.Changes);

        foreach (var ticket in new[] { assigned, ofTeam, ofNobody })
        {
            await world.AgeAsync(ticket.Id, TimeSpan.FromMinutes(120));
        }

        await factory.RunJobsAsync();
        await factory.DeliverAsync();

        Assert.Equal(
            [assigned.Id, ofTeam.Id],
            (await ListAsync(agent)).Items.Where(n => n.Kind == NotificationKind.SlaBreached).Select(n => n.Ticket.Id).OrderBy(id => id == ofTeam.Id));
        Assert.Equal([ofTeam.Id], (await ListAsync(colleague)).Items.Select(n => n.Ticket.Id));
        Assert.Equal([ofNobody.Id], (await ListAsync(manager)).Items.Select(n => n.Ticket.Id));

        foreach (var outsider in new[] { requester, stranger })
        {
            Assert.Equal(0, await CountRowsAsync(outsider));
        }
    }

    [Fact]
    public async Task Preferences_are_respected_and_offer_only_what_can_come()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var requester = await world.AddAsync(Roles.Requester);
        const string path = "/api/v1/notifications/preferences";

        Assert.Equal(7, (await agent.Browser.GetAsync<List<NotificationPreferenceItem>>(path)).Count);
        Assert.Equal(
            [NotificationKind.PriorityChanged, NotificationKind.Commented, NotificationKind.Resolved],
            (await requester.Browser.GetAsync<List<NotificationPreferenceItem>>(path)).Select(p => p.Kind));

        var saved = await agent.Browser.SendAsync<List<NotificationPreferenceItem>>(HttpMethod.Put, path, new { disabled = new[] { "Assigned" } });
        Assert.Equal([NotificationKind.Assigned], saved.Where(p => !p.IsEnabled).Select(p => p.Kind));
        var ticket = await admin.OpenForAsync(world.It, agent, world.Desk);
        await admin.SayAsync(ticket.Id, "Please have a look.");
        await factory.DeliverAsync();
        Assert.Equal([NotificationKind.Commented], await KindsAsync(agent));

        await agent.Browser.SendAsync<List<NotificationPreferenceItem>>(HttpMethod.Put, path, new { disabled = new[] { "Commented", "Commented" } });
        await admin.OpenForAsync(world.It, agent, world.Desk);
        await admin.SayAsync(ticket.Id, "Hello?");
        await factory.DeliverAsync();
        Assert.Equal([NotificationKind.Assigned, NotificationKind.Commented], await KindsAsync(agent));
        // Those of others are theirs.
        Assert.All(await requester.Browser.GetAsync<List<NotificationPreferenceItem>>(path), p => Assert.True(p.IsEnabled));
        await agent.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Put, path, new { disabled = new[] { "Everything" } });
    }

    [Fact]
    public async Task Reading_one_or_all_changes_only_ones_own()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var other = await world.AddAsync(Roles.Agent, world.Desk);
        var mine = new List<Guid>();

        for (var i = 0; i < 3; i++)
        {
            mine.Add((await admin.OpenForAsync(world.It, agent, world.Desk)).Id);
        }

        await admin.OpenForAsync(world.It, other, world.Desk);
        await factory.DeliverAsync();
        var shown = await ListAsync(agent);
        var theirs = (await ListAsync(other)).Items[0];

        await agent.Browser.SendAsync(HttpMethod.Post, $"/api/v1/notifications/{shown.Items[2].Id}/read");
        await agent.Browser.SendAsync(HttpMethod.Post, $"/api/v1/notifications/{shown.Items[2].Id}/read");
        Assert.Equal(new UnreadCount(2, false), await UnreadAsync(agent));
        Assert.Equal(2, (await agent.Browser.GetAsync<PagedResult<NotificationItem>>("/api/v1/notifications?unread=true")).TotalCount);
        await agent.Browser.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"/api/v1/notifications/{theirs.Id}/read");

        // Something arrives while the list is open. It has not been seen, so it stays unread.
        await admin.SayAsync(mine[0], "One more thing.");
        await factory.DeliverAsync();
        using var response = await agent.Browser.PostAsync("/api/v1/notifications/read-all", new { through = shown.Items[0].CreatedAt });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(new UnreadCount(1, false), await UnreadAsync(agent));
        Assert.Equal(new UnreadCount(1, false), await UnreadAsync(other));
    }

    [Fact]
    public async Task Counting_stops_at_a_hundred()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await admin.OpenAsync(world.It);
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            WITH events AS (
                INSERT INTO nexus.ticket_history (id, ticket_id, actor_id, action, is_internal, changes, occurred_at)
                SELECT gen_random_uuid(), {ticket.Id}, {admin.Id}, 'CommentAdded', false, '[]', now() FROM generate_series(1, 150) RETURNING id)
            INSERT INTO nexus.notifications (id, user_id, event_id, ticket_id, kind, is_internal, created_at)
            SELECT gen_random_uuid(), {agent.Id}, id, {ticket.Id}, 'Commented', false, now() FROM events
            """,
            Cancellation));

        Assert.Equal(new UnreadCount(99, true), await UnreadAsync(agent));
        Assert.Equal(150, (await ListAsync(agent)).TotalCount);
    }

    /// <summary>
    /// Work that failed can be retried weeks later, and what was waiting during an update belongs to the time
    /// before. Both still reach the audit log.
    /// </summary>
    [Fact]
    public async Task Nobody_is_notified_about_the_past()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var old = await admin.OpenForAsync(world.It, agent, world.Desk);
        var past = await admin.OpenForAsync(world.It, agent, world.Desk);
        await factory.WithDbAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE nexus.outbox_messages SET occurred_at = now() - interval '25 hours' WHERE payload->>'ticketId' = {old.Id.ToString()}", Cancellation);
            var flag = """{"isPast": true}""";
            return await db.Database.ExecuteSqlAsync(
                $"UPDATE nexus.outbox_messages SET payload = payload || {flag}::jsonb WHERE payload->>'ticketId' = {past.Id.ToString()}", Cancellation);
        });

        await factory.DeliverAsync();

        Assert.Equal(0, await CountRowsAsync(agent));
        Assert.Equal(2, await factory.WithDbAsync(db =>
            db.AuditLog.CountAsync(a => a.EntityId == old.Id || a.EntityId == past.Id, Cancellation)));
    }

    /// <summary>A role without the permission to read tickets, which an administrator can make, opens nothing.</summary>
    [Fact]
    public async Task Without_the_permission_to_read_tickets_there_is_nothing_to_see()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var super = await world.AddAsync(Roles.SuperAdmin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await super.OpenForAsync(world.It, agent, world.Desk);
        await factory.DeliverAsync();
        Assert.Equal(1, (await UnreadAsync(agent)).Count);
        await super.ChangeRoleAsync(Roles.Agent, [.. Roles.DefaultPermissions[Roles.Agent].Except([Permissions.TicketsRead])]);

        try
        {
            Assert.Empty((await ListAsync(agent)).Items);
            Assert.Equal(0, (await UnreadAsync(agent)).Count);
            await super.SayAsync(ticket.Id, "Hello?");
            await factory.DeliverAsync();
            Assert.Equal(1, await CountRowsAsync(agent));
        }
        finally
        {
            await super.ChangeRoleAsync(Roles.Agent, [.. Roles.DefaultPermissions[Roles.Agent]]);
        }
    }

    private static Task<TicketDetail> SendAsync(Person person, TicketDetail ticket, string action, object body) =>
        person.Browser.SendAsync<TicketDetail>(HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/{action}", body);

    private static Task<PagedResult<NotificationItem>> ListAsync(Person person) =>
        person.Browser.GetAsync<PagedResult<NotificationItem>>("/api/v1/notifications?pageSize=100");

    private static async Task<List<NotificationKind>> KindsAsync(Person person) => [.. (await ListAsync(person)).Items.Select(n => n.Kind)];

    private static Task<UnreadCount> UnreadAsync(Person person) => person.Browser.GetAsync<UnreadCount>("/api/v1/notifications/unread-count");

    private Task<int> CountRowsAsync(Person person) => factory.WithDbAsync(db =>
        db.Notifications.CountAsync(n => n.UserId == person.Id, Cancellation));

    /// <summary>Another consumer, which is registered later and always fails.</summary>
    private sealed class Failing : IOutboxConsumer
    {
        public int Calls { get; private set; }

        public bool WantsToHear(string type) => true;

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("Not today.");
        }
    }
}
