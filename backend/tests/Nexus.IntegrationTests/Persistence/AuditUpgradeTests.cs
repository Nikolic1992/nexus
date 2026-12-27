using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Operations;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Persistence;

/// <summary>The migration on a database that Phase 6 has been working in.</summary>
public sealed class AuditUpgradeTests
{
    private const string Before = "AddSlaAndWorkflow";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Waiting_messages_are_delivered_failed_events_appear_and_administrators_may_look()
    {
        await using var factory = new NexusApiFactory();
        await factory.WithDbAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(Before, Cancellation);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.roles (id, name, normalized_name, concurrency_stamp)
                SELECT gen_random_uuid(), name, upper(name), 'x' FROM unnest({new[] { Roles.Admin, Roles.SuperAdmin, Roles.Manager }}) name
                """,
                Cancellation);
            // As Phase 6 left them, with one permission taken away on purpose.
            return await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.role_permissions (role_id, permission)
                SELECT id, permission FROM nexus.roles, unnest(ARRAY['tickets.read', 'tickets.create', 'sla.manage']) permission
                """,
                Cancellation);
        });
        var (organizationId, departmentId, admin) = await OldDatabase.AddPersonAsync(factory, Roles.Admin);
        using var browser = admin.Browser;
        var (ticketId, historyId, eventId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await factory.WithDbAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.tickets (id, organization_id, subject, description, status, priority, requester_id, department_id, version, created_at, updated_at)
                VALUES ({ticketId}, {organizationId}, 'Old', 'x', 'Open', 'High', {admin.Id}, {departmentId}, 3, now() - interval '2 days', now() - interval '1 day')
                """,
                Cancellation);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.ticket_history (id, ticket_id, actor_id, action, is_internal, changes, occurred_at)
                VALUES ({historyId}, {ticketId}, NULL, 'SlaBreached', true, '[]', now() - interval '1 day')
                """,
                Cancellation);
            // Written by the interceptor of Phase 6, and never delivered to anybody since.
            var payload = $$"""{"ticketId":"{{ticketId}}","historyId":"{{historyId}}","actorId":null,"isInternal":true}""";
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.outbox_messages (id, type, payload, occurred_at, attempts, next_attempt_at)
                VALUES (gen_random_uuid(), 'ticket.sla_breached', {payload}::jsonb, now() - interval '1 day', 0, now() - interval '1 day')
                """,
                Cancellation);
            return await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.automation_events (id, ticket_id, kind, target, occurred_at, attempts, next_attempt_at, failed_at)
                VALUES ({eventId}, {ticketId}, 'SlaBreached', 'Resolution', now() - interval '1 day', 8, now() - interval '1 day', now() - interval '1 day')
                """,
                Cancellation);
        });

        await factory.WithDbAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(cancellationToken: Cancellation);
            return true;
        });

        await admin.Browser.LoginAsync(admin.Email);
        await factory.DeliverAsync();
        var entry = Assert.Single((await admin.Browser.GetAsync<PagedResult<AuditLogItem>>("/api/v1/admin/audit-log")).Items);
        Assert.Equal((historyId, "ticket.sla_breached", null, ticketId), (entry.Id, entry.Action, entry.Actor, entry.EntityId));
        var failed = Assert.Single((await admin.Browser.GetAsync<PagedResult<FailedWorkItem>>("/api/v1/admin/failed-work")).Items);
        Assert.Equal((eventId, null, "Old"), (failed.Id, failed.LastError, failed.Ticket!.Subject));
        Assert.Equal(1, (await admin.Browser.SendAsync<RetryResult>(
            HttpMethod.Post, "/api/v1/admin/failed-work/retry", new { ids = new[] { eventId } })).Retried);
        await factory.RunJobsAsync();

        await factory.WithDbAsync(async db =>
        {
            Assert.Empty(await db.AutomationEvents.ToListAsync(Cancellation));
            Assert.Equal(3, await db.Tickets.Where(t => t.Id == ticketId).Select(t => t.Version).SingleAsync(Cancellation));
            var permissions = await db.RolePermissions
                .Join(db.Roles, p => p.RoleId, r => r.Id, (p, r) => new { r.Name, p.Permission })
                .ToListAsync(Cancellation);
            string[] old = ["sla.manage", "tickets.create", "tickets.read"];
            // The permission of Phase 8b comes with its own migration.
            Assert.Equal(["knowledge.manage", .. old], permissions.Where(p => p.Name == Roles.Manager).Select(p => p.Permission).Order());
            Assert.Equal(["audit.read", "knowledge.manage", "operations.manage", .. old], permissions.Where(p => p.Name == Roles.Admin).Select(p => p.Permission).Order());
            Assert.Equal(["audit.read", "knowledge.manage", "operations.manage", .. old], permissions.Where(p => p.Name == Roles.SuperAdmin).Select(p => p.Permission).Order());
            return true;
        });
    }
}
