using Microsoft.EntityFrameworkCore;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Persistence;

/// <summary>
/// The rows an upgrade test starts from, written with SQL: the model of today knows columns that a database
/// of an earlier version doesn't have.
/// </summary>
internal static class OldDatabase
{
    /// <summary>
    /// An organisation with the department IT, and one person. The role has to exist. Nobody can sign in
    /// before the last migration.
    /// </summary>
    public static Task<(Guid OrganizationId, Guid DepartmentId, Person Person)> AddPersonAsync(NexusApiFactory factory, string role) =>
        factory.WithDbAsync(async db =>
        {
            var (organization, department, user, email) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BrowserClient.NewEmail());
            var hash = new Microsoft.AspNetCore.Identity.PasswordHasher<ApplicationUser>().HashPassword(null!, BrowserClient.Password);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO nexus.organizations (id, name, slug, time_zone_id, created_at, updated_at)
                VALUES ({organization}, 'Old', {$"old-{organization:N}"}, 'Europe/Belgrade', now(), now());
                INSERT INTO nexus.departments (id, organization_id, key, name, is_active, created_at, updated_at)
                VALUES ({department}, {organization}, 'IT', 'IT Support', true, now(), now());
                INSERT INTO nexus.users (id, organization_id, display_name, is_active, created_at, updated_at, user_name, normalized_user_name,
                    email, normalized_email, email_confirmed, password_hash, security_stamp, concurrency_stamp,
                    lockout_enabled, access_failed_count)
                VALUES ({user}, {organization}, {role}, true, now(), now(), {email}, upper({email}),
                    {email}, upper({email}), false, {hash}, 'x', 'x', true, 0);
                INSERT INTO nexus.user_roles (user_id, role_id) SELECT {user}, r.id FROM nexus.roles r WHERE r.name = {role};
                """,
                TestContext.Current.CancellationToken);
            return (organization, department, new Person(user, role, email, new BrowserClient(factory)));
        });
}
