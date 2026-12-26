using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;
using Npgsql;

namespace Nexus.IntegrationTests.Persistence;

public sealed class DatabaseSchemaTests(NexusApiFactory factory) : IAsyncDisposable
{
    private readonly AsyncServiceScope scope = factory.Services.CreateAsyncScope();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private NexusDbContext Db => scope.ServiceProvider.GetRequiredService<NexusDbContext>();

    public ValueTask DisposeAsync() => scope.DisposeAsync();

    [Fact]
    public void The_model_has_no_changes_missing_from_migrations() =>
        Assert.False(Db.Database.HasPendingModelChanges());

    [Fact]
    public async Task No_table_lives_in_the_schema_that_supabase_exposes()
    {
        var tables = await Db.Database
            .SqlQuery<string>($"SELECT tablename::text AS \"Value\" FROM pg_tables WHERE schemaname = 'public'")
            .ToListAsync(Cancellation);

        Assert.Empty(tables);
    }

    [Fact]
    public async Task Seeding_twice_adds_nothing()
    {
        var before = await Db.Departments.CountAsync(Cancellation);

        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(Cancellation);

        Assert.Equal(5, before);
        Assert.Equal(before, await Db.Departments.CountAsync(Cancellation));
    }

    [Fact]
    public async Task Department_keys_are_unique_within_an_organisation()
    {
        var organizationId = await SeededOrganizationIdAsync();
        Db.Departments.Add(Department.Create(organizationId, "it", "Another IT"));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => Db.SaveChangesAsync(Cancellation));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task An_organisation_with_departments_cannot_be_deleted()
    {
        var organizationId = await SeededOrganizationIdAsync();

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            Db.Organizations.Where(o => o.Id == organizationId).ExecuteDeleteAsync(Cancellation));

        // PostgreSQL reports ON DELETE RESTRICT as 23001, distinct from an ordinary 23503.
        Assert.Contains(exception.SqlState, new[] { PostgresErrorCodes.RestrictViolation, PostgresErrorCodes.ForeignKeyViolation });
    }

    private Task<Guid> SeededOrganizationIdAsync() => Db.Organizations
        .Where(o => o.Slug == DatabaseSeeder.OrganizationSlug)
        .Select(o => o.Id)
        .SingleAsync(Cancellation);
}
