using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Persistence;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Sla;

/// <summary>The migration on a database that has been in use, with old tickets in every status.</summary>
public sealed class SlaUpgradeTests
{
    private const string Before = "AddSavedViews";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Old_tickets_keep_what_they_have_and_are_measured_from_the_first_policy_on()
    {
        await using var factory = new NexusApiFactory();
        await MigrateAsync(factory, Before);
        await factory.WithDbAsync(async db => await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nexus.roles (id, name, normalized_name, concurrency_stamp)
            SELECT gen_random_uuid(), name, upper(name), 'x' FROM unnest({new[] { Roles.Admin, Roles.Requester }}) name
            """,
            Cancellation));
        await factory.WithDbAsync(async db => await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nexus.role_permissions (role_id, permission)
            SELECT id, permission FROM nexus.roles, unnest({Roles.DefaultPermissions[Roles.Admin].ToArray()}) permission WHERE name = 'Admin'
            """,
            Cancellation));
        var (organizationId, departmentId, admin) = await OldDatabase.AddPersonAsync(factory, Roles.Admin);
        using var browser = admin.Browser;
        var states = Enum.GetNames<TicketStatus>();
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            WITH added AS (
                INSERT INTO nexus.tickets (id, organization_id, subject, description, status, priority, requester_id,
                    department_id, resolved_at, closed_at, deleted_at, version, created_at, updated_at)
                SELECT gen_random_uuid(), {organizationId}, status || CASE WHEN deleted THEN ' deleted' ELSE '' END, 'x',
                    status, 'High', {admin.Id}, {departmentId},
                    CASE WHEN status IN ('Resolved', 'Closed') THEN now() - interval '80 days' END,
                    CASE WHEN status = 'Closed' THEN now() - interval '70 days' END,
                    CASE WHEN deleted THEN now() END, 7, now() - interval '90 days', now() - interval '60 days'
                FROM unnest({states}) status, unnest(ARRAY[false, true]) deleted
                RETURNING id)
            INSERT INTO nexus.ticket_history (id, ticket_id, actor_id, action, is_internal, changes, occurred_at)
            SELECT gen_random_uuid(), id, {admin.Id}, 'Created', false, '[]', now() - interval '90 days' FROM added
            """,
            Cancellation));

        await MigrateAsync(factory, null);
        await browser.LoginAsync(admin.Email);

        var old = await ListAsync(admin);
        Assert.Equal(states.Order(StringComparer.Ordinal), old.Select(t => t.Subject));
        Assert.All(old, t => Assert.Null(t.Sla));
        Assert.All(old, t => Assert.True(t.UpdatedAt < DateTimeOffset.UtcNow.AddDays(-59)));
        Assert.Equal(admin.Id, Assert.Single(await admin.HistoryAsync(old[0].Id)).Actor!.Id);
        Assert.Equal(0, await factory.WithDbAsync(db => db.SlaTracking.CountAsync(Cancellation)));

        await admin.AddPolicyAsync(await factory.WithDbAsync(db => db.Departments.SingleAsync(d => d.Id == departmentId, Cancellation)), 60, 240);
        await factory.RunJobsAsync();

        foreach (var ticket in old)
        {
            var detail = await admin.ReadAsync(ticket.Id);
            Assert.Equal(7, detail.Version);
            Assert.Single(await admin.HistoryAsync(ticket.Id));
            Assert.All(detail.Sla!, t => Assert.False(t.IsMissed));

            if (ticket.Status is TicketStatus.Resolved or TicketStatus.Closed)
            {
                Assert.Empty(detail.Sla!);
                continue;
            }

            var resolution = Assert.Single(detail.Sla!, t => t.Kind == SlaKind.Resolution);
            Assert.Equal(240, resolution.TargetMinutes);

            if (ticket.Status == TicketStatus.PendingCustomer)
            {
                Assert.Equal((SlaState.Paused, 240), (resolution.State, resolution.RemainingMinutes));
            }
            else
            {
                Assert.Equal(SlaState.OnTrack, resolution.State);
                Assert.True(resolution.DueAt > DateTimeOffset.UtcNow.AddMinutes(235));
            }
        }

        var measured = await factory.WithDbAsync(db =>
            db.SlaTracking.Select(t => db.Tickets.IgnoreQueryFilters().Single(x => x.Id == t.TicketId).Subject).Distinct().ToListAsync(Cancellation));
        Assert.Equal(states.Except(["Resolved", "Closed"]).Order(StringComparer.Ordinal), measured.Order(StringComparer.Ordinal));
    }

    private static Task<bool> MigrateAsync(NexusApiFactory factory, string? target) => factory.WithDbAsync(async db =>
    {
        await db.GetInfrastructure().GetRequiredService<IMigrator>().MigrateAsync(target, Cancellation);
        return true;
    });

    private static async Task<List<TicketListItem>> ListAsync(Person person) =>
        [.. (await person.Browser.GetAsync<PagedResult<TicketListItem>>("/api/v1/tickets?sort=subject&pageSize=100")).Items];
}
