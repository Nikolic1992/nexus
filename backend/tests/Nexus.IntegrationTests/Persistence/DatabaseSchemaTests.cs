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
        var before = await CountSeededAsync();

        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(Cancellation);

        Assert.Equal((5, 10, 17), before);
        Assert.Equal(before, await CountSeededAsync());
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

    [Fact]
    public async Task A_pair_of_related_tickets_has_one_row_and_no_ticket_is_related_to_itself()
    {
        var id = Guid.NewGuid();

        var exception = await Assert.ThrowsAsync<PostgresException>(() => Db.Database.ExecuteSqlAsync(
            $"INSERT INTO nexus.related_tickets (ticket_id, related_ticket_id) VALUES ({id}, {id})", Cancellation));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }

    private async Task<(int Departments, int Teams, int Categories)> CountSeededAsync()
    {
        // Other tests add organisations of their own at the same time.
        var organizationId = await SeededOrganizationIdAsync();
        var departments = Db.Departments.Where(d => d.OrganizationId == organizationId).Select(d => d.Id);

        return (
            await departments.CountAsync(Cancellation),
            await Db.Teams.CountAsync(t => departments.Contains(t.DepartmentId), Cancellation),
            await Db.TicketCategories.CountAsync(c => departments.Contains(c.DepartmentId), Cancellation));
    }

    private Task<Guid> SeededOrganizationIdAsync() => Db.Organizations
        .Where(o => o.Slug == DatabaseSeeder.OrganizationSlug)
        .Select(o => o.Id)
        .SingleAsync(Cancellation);
}
