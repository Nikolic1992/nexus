using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Persistence;

/// <summary>
/// The seeder gives permissions only to roles that it creates, so on a database that was seeded before this
/// phase the migration has to give the new one.
/// </summary>
public sealed class KnowledgeBaseUpgradeTests
{
    private const string Before = "AddNotificationsAndAdministration";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Roles_that_exist_receive_the_new_permission_and_keep_everything_else()
    {
        await using var factory = new NexusApiFactory();
        // The Manager was changed since, somebody removed everything from the Agent, and the Admin has the
        // permission already. The Requester was given something as well.
        var before = new Dictionary<string, string[]>
        {
            [Roles.SuperAdmin] = [.. Permissions.All.Except([Permissions.KnowledgeManage])],
            [Roles.Admin] = [Permissions.TicketsRead, Permissions.KnowledgeManage],
            [Roles.Manager] = [Permissions.TicketsRead],
            [Roles.Agent] = [],
            [Roles.Requester] = [Permissions.TicketsRead, Permissions.TicketsCreate],
        };
        await factory.WithDbAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(Before, Cancellation);

            foreach (var (role, permissions) in before)
            {
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO nexus.roles (id, name, normalized_name, concurrency_stamp, version)
                    VALUES (gen_random_uuid(), {role}, upper({role}), 'x', 7);
                    INSERT INTO nexus.role_permissions (role_id, permission)
                    SELECT r.id, p FROM nexus.roles r, unnest({permissions}) p WHERE r.name = {role}
                    """,
                    Cancellation);
            }

            return true;
        });

        await MigrateAsync(null);

        // The version rises only where something changed.
        var after = await RolesAsync();
        Assert.Equal(Describe(8, Permissions.All), after[Roles.SuperAdmin]);
        Assert.Equal(Describe(7, before[Roles.Admin]), after[Roles.Admin]);
        Assert.Equal(Describe(8, [Permissions.TicketsRead, Permissions.KnowledgeManage]), after[Roles.Manager]);
        Assert.Equal(Describe(8, [Permissions.KnowledgeManage]), after[Roles.Agent]);
        Assert.Equal(Describe(7, before[Roles.Requester]), after[Roles.Requester]);

        // Taken away later, it stays away.
        await factory.WithDbAsync(db => db.RolePermissions
            .Where(p => p.Permission == Permissions.KnowledgeManage && db.Roles.Any(r => r.Id == p.RoleId && r.Name == Roles.Agent))
            .ExecuteDeleteAsync(Cancellation));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(Cancellation);
        }

        Assert.Equal(Describe(8, []), (await RolesAsync())[Roles.Agent]);

        // And back.
        await MigrateAsync(Before);
        Assert.False(await factory.WithDbAsync(db =>
            db.RolePermissions.AnyAsync(p => p.Permission == Permissions.KnowledgeManage, Cancellation)));

        Task<bool> MigrateAsync(string? target) => factory.WithDbAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(target, Cancellation);
            return true;
        });

        Task<Dictionary<string, string>> RolesAsync() => factory.WithDbAsync(async db =>
        {
            var roles = await db.Roles.AsNoTracking().ToListAsync(Cancellation);
            var permissions = await db.RolePermissions.AsNoTracking().ToListAsync(Cancellation);
            return roles.ToDictionary(
                r => r.Name!,
                r => Describe(r.Version, permissions.Where(p => p.RoleId == r.Id).Select(p => p.Permission)));
        });
    }

    private static string Describe(int version, IEnumerable<string> permissions) =>
        $"{version}: {string.Join(' ', permissions.Order(StringComparer.Ordinal))}";
}
