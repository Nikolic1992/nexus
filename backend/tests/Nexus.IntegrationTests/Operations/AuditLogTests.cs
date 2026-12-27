using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;
using Npgsql;

namespace Nexus.IntegrationTests.Operations;

public sealed class AuditLogTests(JobsDatabase database) : IClassFixture<JobsDatabase>
{
    private const string Log = "/api/v1/admin/audit-log";

    private readonly NexusApiFactory factory = database.Host;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Changes_to_policies_hours_and_rules_are_recorded_with_what_was_there_before()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        var policy = await admin.AddPolicyAsync(world.It, 60, 240, hours: hours.Id);
        await admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Put, $"/api/v1/sla/policies/{policy.Id}", new
        {
            name = "IT",
            departmentId = world.It.Id,
            businessHoursId = hours.Id,
            warningPercent = 70,
            targets = policy.Targets.Select(t => new { t.Priority, FirstResponseMinutes = 30, t.ResolutionMinutes }),
            version = policy.Version,
        });
        // One that is refused leaves nothing behind.
        await admin.Browser.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Delete, $"/api/v1/sla/policies/{policy.Id}?version={policy.Version}");
        using var deleted = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/sla/policies/{policy.Id}?version={policy.Version + 1}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var rule = await admin.AddRuleAsync("Urgent", new { departmentId = world.It.Id, setPriority = "High" });

        var entries = await ReadAsync(admin);

        Assert.Equal(
            ["workflow_rule.created", "sla_policy.deleted", "sla_policy.changed", "sla_policy.created", "business_hours.created"],
            entries.Select(e => e.Action));
        Assert.All(entries, e => Assert.Equal((admin.Id, admin.Name), (e.Actor!.Id, e.Actor.DisplayName)));
        Assert.Equal((AuditEntities.WorkflowRule, rule.Id, "Urgent"), (entries[0].EntityType, entries[0].EntityId, entries[0].EntityName));
        Assert.Contains(new AuditChange("name", policy.Name, "IT"), entries[2].Changes);
        Assert.Contains(new AuditChange("warningPercent", "80", "70"), entries[2].Changes);
        Assert.Contains(new AuditChange("Critical first response, minutes", "60", "30"), entries[2].Changes);
        Assert.DoesNotContain(entries[2].Changes, c => c.Field.EndsWith("resolution, minutes", StringComparison.Ordinal));
        Assert.Contains(new AuditChange("department", "IT Support", null), entries[1].Changes);
        Assert.Contains(new AuditChange("department", null, "IT Support"), entries[3].Changes);
    }

    [Fact]
    public async Task What_happens_to_tickets_arrives_with_the_outbox_and_without_long_texts()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var requester = await world.AddAsync(Roles.Requester);
        await world.AddExampleRuleAsync(admin);
        var ticket = await requester.OpenCriticalAsync(world.It);
        await factory.RunJobsAsync();
        ticket = await admin.ReadAsync(ticket.Id);
        await admin.Browser.SendAsync<TicketDetail>(
            HttpMethod.Patch, $"/api/v1/tickets/{ticket.Id}", new { ticket.Version, subject = "Half of it is down", description = "My password is hunter2." });
        await admin.SayAsync(ticket.Id, "Between us.", isInternal: true);
        using var deletion = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{ticket.Id}?version={ticket.Version + 1}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        await factory.DeliverAsync();

        var entries = await ReadAsync(admin, $"entityId={ticket.Id}");

        Assert.Equal(
            ["ticket.deleted", "ticket.comment_added", "ticket.edited", "ticket.assignment_changed", "ticket.created"],
            entries.Where(e => e.Action != "ticket.rule_applied").Select(e => e.Action));
        Assert.All(entries, e => Assert.Equal((AuditEntities.Ticket, ticket.Number), (e.EntityType, e.EntityName)));
        var edit = entries.Single(e => e.Action == "ticket.edited");
        Assert.Contains(new AuditChange("subject", "Everything is down", "Half of it is down"), edit.Changes);
        Assert.Contains(new AuditChange("description", null, null), edit.Changes);
        Assert.Equal(["ticket.assignment_changed", "ticket.rule_applied"], (await ReadAsync(admin, "actor=none")).Select(e => e.Action).Order());
        Assert.Equal(["ticket.created"], (await ReadAsync(admin, $"actor={requester.Id}")).Select(e => e.Action));
        Assert.Equal(["ticket.deleted"], (await ReadAsync(admin, "action=ticket.deleted")).Select(e => e.Action));
        Assert.Empty(await ReadAsync(admin, "to=2020-01-01"));
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{Log}?action=nonsense");
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{Log}?actor=somebody");
        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{Log}?entity={ticket.Id}");
    }

    [Theory]
    [InlineData(Roles.Requester, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Agent, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Manager, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Admin, HttpStatusCode.OK)]
    [InlineData(Roles.SuperAdmin, HttpStatusCode.OK)]
    public async Task Only_administrators_read_it(string role, HttpStatusCode expected)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(role, world.Desk);
        Assert.Equal(expected, await person.Browser.StatusOfAsync(Log));

        using var nobody = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await nobody.StatusOfAsync(Log));
    }

    /// <summary>The log speaks of every department, which the permission alone must not open up.</summary>
    [Fact]
    public async Task The_permission_does_not_help_somebody_who_sees_only_their_department()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var other = await TicketWorld.CreateAsync(factory);
        var manager = await world.AddAsync(Roles.Manager, world.Desk);
        await manager.OpenAsync(world.It);
        await factory.DeliverAsync();
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"INSERT INTO nexus.role_permissions SELECT id, {Permissions.AuditRead} FROM nexus.roles WHERE name = {Roles.Manager}", Cancellation));
        await factory.Services.GetRequiredService<HybridCache>().RemoveAsync($"perm:{manager.Id}", Cancellation);

        var problem = await manager.Browser.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Log);
        Assert.Contains("whole organisation", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);

        // Nor does it reach another organisation.
        Assert.Empty(await ReadAsync(await other.AddAsync(Roles.Admin)));
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"DELETE FROM nexus.role_permissions WHERE permission = {Permissions.AuditRead} AND role_id = (SELECT id FROM nexus.roles WHERE name = {Roles.Manager})",
            Cancellation));
    }

    [Fact]
    public async Task What_people_do_with_their_account_is_recorded_without_any_secret()
    {
        const string newPassword = "another good password";
        using var browser = new BrowserClient(factory);
        var user = await browser.RegisterAsync();
        var firstToken = browser.RefreshToken!;
        await browser.SendAsync<JsonElement>(HttpMethod.Patch, "/api/v1/auth/me", new { displayName = "New Name" });
        using (var changed = await browser.PostAsync(
            "/api/v1/auth/change-password", new { currentPassword = BrowserClient.Password, newPassword }))
        {
            Assert.True(changed.IsSuccessStatusCode);
        }

        await browser.LoginAsync(user.Email, newPassword);
        using (var signedOut = await browser.PostAsync("/api/v1/auth/logout-everywhere"))
        {
            Assert.True(signedOut.IsSuccessStatusCode);
        }

        var (entries, everything, secrets) = await factory.WithDbAsync(async db =>
        {
            var account = await db.Users.SingleAsync(u => u.Id == user.Id, Cancellation);
            return (
                await db.AuditLog.Where(a => a.EntityId == user.Id).OrderBy(a => a.OccurredAt).ToListAsync(Cancellation),
                string.Join('\n', await db.Database.SqlQuery<string>($"SELECT row_to_json(a)::text AS \"Value\" FROM nexus.audit_log a").ToListAsync(Cancellation)),
                new[] { account.PasswordHash!, account.SecurityStamp!, firstToken, browser.AccessToken!, BrowserClient.Password, newPassword });
        });

        Assert.Equal(
            [AuditActions.UserRegistered, AuditActions.UserRenamed, AuditActions.PasswordChanged, AuditActions.SignedOutEverywhere],
            entries.Select(e => e.Action));
        Assert.All(entries, e => Assert.Equal(user.Id, e.ActorId));
        Assert.Equal([new AuditChange("displayName", "Test Person", "New Name")], entries[1].Changes);
        Assert.Empty(entries[2].Changes);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, everything, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Entries_cannot_be_changed_or_removed()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await admin.AddHoursAsync();
        var before = await ReadAsync(admin);

        foreach (var attempt in new FormattableString[]
        {
            $"UPDATE nexus.audit_log SET actor_id = NULL",
            $"DELETE FROM nexus.audit_log",
            $"TRUNCATE nexus.audit_log",
        })
        {
            var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
                factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(attempt, Cancellation)));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        }

        Assert.Equal(before.Select(e => e.Id), (await ReadAsync(admin)).Select(e => e.Id));
    }

    private static async Task<IReadOnlyList<AuditLogItem>> ReadAsync(Person person, string query = "") =>
        [.. (await person.Browser.GetAsync<PagedResult<AuditLogItem>>($"{Log}?pageSize=100&{query}")).Items];
}
