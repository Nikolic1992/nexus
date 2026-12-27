using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Notifications;
using Nexus.Application.Identity;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Administration;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Sla;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Persistence;

/// <summary>The migration on a database that Phase 7 has been working in.</summary>
public sealed class AdministrationUpgradeTests
{
    private const string Before = "AddAuditLogAndRetries";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Everything_from_before_can_be_administered_and_nobody_is_notified_about_it()
    {
        await using var factory = new NexusApiFactory();
        var (organization, it, desk, category, admin, agent, ticket, history) = (
            Guid.CreateVersion7(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await factory.WithDbAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(Before, Cancellation);
            // As Phase 7 left them. The Manager lost everything but reading, on purpose.
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.roles (id, name, normalized_name, concurrency_stamp)
                SELECT gen_random_uuid(), name, upper(name), 'x' FROM unnest({Roles.DefaultPermissions.Keys.ToArray()}) name
                """,
                Cancellation);

            foreach (var (role, permissions) in Roles.DefaultPermissions)
            {
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO nexus.role_permissions (role_id, permission)
                    SELECT r.id, p FROM nexus.roles r, unnest({(role == Roles.Manager ? [Permissions.TicketsRead] : permissions.ToArray())}) p WHERE r.name = {role}
                    """,
                    Cancellation);
            }

            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.organizations (id, name, slug, time_zone_id, created_at, updated_at)
                VALUES ({organization}, 'Old', {DatabaseSeeder.OrganizationSlug}, 'Europe/Belgrade', now(), now());
                INSERT INTO nexus.departments (id, organization_id, key, name, is_active, created_at, updated_at)
                VALUES ({it}, {organization}, 'IT', 'IT', true, now(), now());
                INSERT INTO nexus.teams (id, department_id, name, is_active, created_at, updated_at) VALUES ({desk}, {it}, 'Desk', true, now(), now());
                INSERT INTO nexus.ticket_categories (id, department_id, name, is_active, created_at, updated_at) VALUES ({category}, {it}, 'Old', true, now(), now());
                """,
                Cancellation);

            foreach (var (id, role) in new[] { (admin, Roles.SuperAdmin), (agent, Roles.Agent) })
            {
                var email = $"{role}@nexus.example";
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO nexus.users (id, organization_id, display_name, is_active, created_at, updated_at, user_name, normalized_user_name,
                        email, normalized_email, email_confirmed, password_hash, security_stamp, concurrency_stamp, lockout_enabled, access_failed_count)
                    VALUES ({id}, {organization}, {role}, true, now(), now(), {email}, upper({email}), {email}, upper({email}), false,
                        {new Microsoft.AspNetCore.Identity.PasswordHasher<ApplicationUser>().HashPassword(null!, BrowserClient.Password)}, 'x', 'x', true, 0);
                    INSERT INTO nexus.user_roles (user_id, role_id) SELECT {id}, r.id FROM nexus.roles r WHERE r.name = {role};
                    INSERT INTO nexus.team_members (team_id, user_id) VALUES ({desk}, {id});
                    """,
                    Cancellation);
            }

            var payload = $$"""{"ticketId":"{{ticket}}","historyId":"{{history}}","actorId":"{{admin}}","isInternal":false}""";
            return await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.tickets (id, organization_id, subject, description, status, priority, requester_id, department_id, team_id, assignee_id, category_id, version, created_at, updated_at)
                VALUES ({ticket}, {organization}, 'Old', 'x', 'Open', 'High', {admin}, {it}, {desk}, {agent}, {category}, 3, now(), now());
                INSERT INTO nexus.ticket_assignments (id, ticket_id, assignee_id, started_at) VALUES (gen_random_uuid(), {ticket}, {agent}, now());
                INSERT INTO nexus.ticket_history (id, ticket_id, actor_id, action, is_internal, changes, occurred_at)
                VALUES ({history}, {ticket}, {admin}, 'CommentAdded', false, '[]', now());
                INSERT INTO nexus.outbox_messages (id, type, payload, occurred_at, attempts, next_attempt_at)
                VALUES (gen_random_uuid(), 'ticket.comment_added', {payload}::jsonb, now(), 0, now());
                """,
                Cancellation);
        });

        await factory.WithDbAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(cancellationToken: Cancellation);
            return true;
        });
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(Cancellation);
        }

        await factory.DeliverAsync();
        await factory.WithDbAsync(async db =>
        {
            Assert.Empty(await db.Notifications.ToListAsync(Cancellation));
            Assert.Equal(1, await db.AuditLog.CountAsync(a => a.EntityId == ticket, Cancellation));
            Assert.False(await db.OutboxMessages.AnyAsync(m => m.ProcessedAt == null, Cancellation));
            Assert.Equal(3, await db.Tickets.Where(t => t.Id == ticket).Select(t => t.Version).SingleAsync(Cancellation));
            return true;
        });

        // Rows that never had a version can be changed, and what happens from now on is told.
        using var browser = new BrowserClient(factory);
        await browser.LoginAsync($"{Roles.SuperAdmin}@nexus.example");
        var person = new Person(admin, Roles.SuperAdmin, "", browser);
        // What Phase 8b adds, and nothing that was taken away.
        Assert.Equal([Permissions.KnowledgeManage, Permissions.TicketsRead], (await person.RoleAsync(Roles.Manager)).Permissions.Order());
        await person.SayAsync(ticket, "After the update.");
        await factory.DeliverAsync();
        using var agentBrowser = new BrowserClient(factory);
        await agentBrowser.LoginAsync($"{Roles.Agent}@nexus.example");
        Assert.Single((await agentBrowser.GetAsync<PagedResult<NotificationItem>>("/api/v1/notifications")).Items);

        await browser.SendAsync<ManagedCategory>(HttpMethod.Put, $"/api/v1/categories/{category}", new { name = "New", isActive = false, version = 1 });
        await browser.SendAsync<ManagedTeam>(HttpMethod.Put, $"/api/v1/teams/{desk}", new { name = "New", isActive = true, version = 1 });
        await browser.SendAsync<ManagedDepartment>(HttpMethod.Put, $"/api/v1/departments/{it}", new { name = "New", isActive = true, version = 1 });
        await browser.SendAsync<OrganizationSettings>(HttpMethod.Put, "/api/v1/admin/settings", new { timeZone = "UTC", version = 1 });
        await person.ChangeRoleAsync(Roles.Manager, Permissions.TicketsRead, Permissions.ReportsRead);
        Assert.Equal(System.Net.HttpStatusCode.OK, await person.TryChangeUserAsync(agent, Roles.Agent, isActive: false, version: 1));
    }
}
