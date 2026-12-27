using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketHistoryTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_change_is_recorded_with_who_when_and_what()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var due = new DateTimeOffset(2041, 5, 6, 7, 8, 9, TimeSpan.Zero);
        var ticket = await requester.OpenAsync(world.It);
        var other = await agent.OpenAsync(world.It);
        var path = $"/api/v1/tickets/{ticket.Id}";

        await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Patch, path, new
        {
            version = 1,
            subject = "Printer smokes",
            priority = "High",
            categoryId = world.Hardware.Id,
            dueAt = due,
            tags = new[] { "Fire", "printer" },
        });
        await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"{path}/assign", new { version = 2, teamId = world.Desk.Id, assigneeId = agent.Id });
        await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Post, $"{path}/status", new { version = 3, status = "InProgress" });
        await agent.SayAsync(ticket.Id, "On my way");
        await agent.AttachAsync(ticket.Id, "photo.txt", "x"u8.ToArray());
        await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Post, $"{path}/related", new { number = other.Number });
        await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Delete, $"{path}/related/{other.Id}");

        var history = (await agent.Browser.GetAsync<PagedResult<TicketHistoryItem>>($"{path}/history")).Items.Reverse().ToList();

        Assert.Equal(
            [
                TicketAction.Created, TicketAction.PriorityChanged, TicketAction.Edited, TicketAction.AssignmentChanged,
                TicketAction.StatusChanged, TicketAction.CommentAdded, TicketAction.AttachmentAdded,
                TicketAction.RelatedTicketAdded, TicketAction.RelatedTicketRemoved,
            ],
            history.OrderBy(h => h.OccurredAt).ThenBy(h => h.Action == TicketAction.Edited).Select(h => h.Action));
        Assert.Equal(requester.Id, history.Single(h => h.Action == TicketAction.Created).Actor?.Id);
        Assert.All(history.Where(h => h.Action != TicketAction.Created), h => Assert.Equal(agent.Id, h.Actor?.Id));
        Assert.Equal([new TicketChange("priority", "Medium", "High")], ChangesOf(TicketAction.PriorityChanged));
        Assert.Equal(
            [
                new TicketChange("category", null, "Hardware"),
                new TicketChange("dueAt", null, "2041-05-06T07:08:09Z"),
                new TicketChange("subject", "Printer is on fire", "Printer smokes"),
                new TicketChange("tags", null, "fire, printer"),
            ],
            ChangesOf(TicketAction.Edited).OrderBy(c => c.Field));
        Assert.Equal(
            [new TicketChange("team", null, "Service Desk"), new TicketChange("assignee", null, agent.Name)],
            ChangesOf(TicketAction.AssignmentChanged));
        Assert.Equal([new TicketChange("status", "New", "InProgress")], ChangesOf(TicketAction.StatusChanged));
        Assert.Equal([new TicketChange("attachment", null, "photo.txt")], ChangesOf(TicketAction.AttachmentAdded));
        Assert.Equal([new TicketChange("relatedTicket", null, other.Number)], ChangesOf(TicketAction.RelatedTicketAdded));

        IReadOnlyList<TicketChange> ChangesOf(TicketAction action) => history.Single(h => h.Action == action).Changes;
    }

    [Fact]
    public async Task A_link_does_not_give_away_the_number_of_a_ticket_that_is_hidden()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await admin.OpenAsync(world.It);
        var secret = await admin.OpenAsync(world.Hr);
        var open = await admin.OpenAsync(world.It);
        foreach (var number in new[] { secret.Number, open.Number })
        {
            await admin.Browser.SendAsync<TicketDetail>(HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/related", new { number });
        }

        Assert.Equal([open.Number, secret.Number], await NumbersAsync(admin));
        Assert.Equal([open.Number], await NumbersAsync(agent));

        async Task<List<string?>> NumbersAsync(Person person)
        {
            var history = await person.Browser.GetAsync<PagedResult<TicketHistoryItem>>($"/api/v1/tickets/{ticket.Id}/history");
            var activity = await person.Browser.GetAsync<List<DashboardActivityItem>>("/api/v1/dashboard/activity");
            var links = history.Items.Where(h => h.Action == TicketAction.RelatedTicketAdded).ToList();
            var onDashboard = activity.Where(a => a.Ticket.Id == ticket.Id && a.Action == TicketAction.RelatedTicketAdded).ToList();

            // That something was linked stays visible. Only the number is left out.
            Assert.Equal((2, 2), (links.Count, onDashboard.Count));
            Assert.Equal(links.SelectMany(l => l.Changes), onDashboard.SelectMany(l => l.Changes));
            return [.. links.SelectMany(l => l.Changes).Select(c => c.To)];
        }
    }

    [Fact]
    public async Task Each_entry_has_one_outbox_message_that_names_nothing_but_identifiers()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It, "Confidential subject");
        await admin.SayAsync(ticket.Id, "Confidential note", isInternal: true);
        using var deleted = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{ticket.Id}?version=1");

        var (history, messages) = await RowsAsync(factory, ticket.Id);

        Assert.Equal(["ticket.comment_added", "ticket.created", "ticket.deleted"], messages.Select(m => m.Type).Order());
        Assert.Equal(
            history.Select(h => h.Id).Order(),
            messages.Select(m => JsonDocument.Parse(m.Payload).RootElement.GetProperty("historyId").GetGuid()).Order());
        Assert.All(messages, m =>
        {
            Assert.DoesNotContain("Confidential", m.Payload, StringComparison.Ordinal);
            Assert.Null(m.ProcessedAt);
        });
    }

    [Fact]
    public async Task A_change_that_changes_nothing_leaves_no_trace()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        var path = $"/api/v1/tickets/{ticket.Id}";

        var edited = await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, path, new { version = 1, subject = ticket.Subject, priority = "Medium", tags = Array.Empty<string>() });
        var assigned = await agent.Browser.SendAsync<TicketDetail>(HttpMethod.Post, $"{path}/assign", new { version = 1 });

        Assert.Equal((1, 1), (edited.Version, assigned.Version));
        Assert.Equal(ticket.UpdatedAt, assigned.UpdatedAt);
        Assert.Single((await RowsAsync(factory, ticket.Id)).History);
    }

    /// <summary>The failure comes after all rows were written and before the transaction commits.</summary>
    [Fact]
    public async Task A_change_that_fails_leaves_neither_history_nor_messages()
    {
        var fault = new FaultInterceptor();
        var folder = Directory.CreateTempSubdirectory("nexus-test-").FullName;
        await using var host = factory.WithWebHostBuilder(b => b
            .UseSetting("FileStorage:RootPath", folder)
            .ConfigureTestServices(services =>
                services.ConfigureDbContext<NexusDbContext>(options => options.AddInterceptors(fault))));
        using var world = await TicketWorld.CreateAsync(host);
        var admin = await world.AddAsync(Roles.Admin);
        var ticket = await admin.OpenAsync(world.It);
        var path = $"/api/v1/tickets/{ticket.Id}";
        var marker = $"fault-{Guid.NewGuid():N}";

        foreach (var (method, address, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, "/api/v1/tickets", new { subject = marker, description = "x", departmentId = world.It.Id }),
            (HttpMethod.Patch, path, new { version = 1, subject = "Changed" }),
            (HttpMethod.Post, $"{path}/assign", new { version = 1, teamId = world.Desk.Id }),
            (HttpMethod.Post, $"{path}/status", new { version = 1, status = "Open" }),
            (HttpMethod.Post, $"{path}/comments", new { body = marker }),
            (HttpMethod.Post, $"{path}/attachments", Person.FileForm("a.txt", "x"u8.ToArray())),
            (HttpMethod.Delete, $"{path}?version=1", null),
        })
        {
            fault.IsArmed = true;
            var problem = await admin.Browser.RefusedAsync(HttpStatusCode.InternalServerError, method, address, body);
            Assert.Equal("server.unexpected", problem.GetProperty("code").GetString());
            Assert.False(fault.IsArmed, $"{method} {address} did not save anything.");
        }

        fault.IsArmed = true;
        using var create = await admin.Browser.SendAsync(
            HttpMethod.Post,
            "/api/v1/tickets",
            new { subject = marker, description = "x", departmentId = world.It.Id },
            request => request.Headers.Add("Idempotency-Key", marker));
        Assert.Equal(HttpStatusCode.InternalServerError, create.StatusCode);

        Assert.Equivalent(ticket, await admin.ReadAsync(ticket.Id), strict: true);
        var (history, messages) = await RowsAsync(host, ticket.Id);
        Assert.Single(history);
        Assert.Single(messages);
        await host.WithDbAsync(async db =>
        {
            Assert.False(await db.Tickets.AnyAsync(t => t.Subject == marker, Cancellation));
            Assert.False(await db.IdempotencyRecords.AnyAsync(r => r.Key == marker, Cancellation));
            Assert.False(await db.TicketComments.AnyAsync(c => c.TicketId == ticket.Id, Cancellation));
            Assert.False(await db.TicketAttachments.AnyAsync(a => a.TicketId == ticket.Id, Cancellation));
            return true;
        });
        Assert.Empty(Directory.GetFiles(folder, "*", SearchOption.AllDirectories));
        Directory.Delete(folder, recursive: true);
    }

    private static async Task<(List<TicketHistoryEntry> History, List<OutboxMessage> Messages)> RowsAsync(
        WebApplicationFactory<Program> host, Guid ticketId) => await host.WithDbAsync(async db =>
    {
        var payload = $$"""{"ticketId":"{{ticketId}}"}""";
        return (
            await db.TicketHistory.AsNoTracking().Where(h => h.TicketId == ticketId).ToListAsync(Cancellation),
            await db.OutboxMessages.AsNoTracking()
                .Where(m => EF.Functions.JsonContains(m.Payload, payload)).ToListAsync(Cancellation));
    });

    /// <summary>Fails one save after its statements have run.</summary>
    private sealed class FaultInterceptor : SaveChangesInterceptor
    {
        public bool IsArmed { get; set; }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (IsArmed)
            {
                IsArmed = false;
                throw new InvalidOperationException("Injected by a test.");
            }

            return ValueTask.FromResult(result);
        }
    }
}
