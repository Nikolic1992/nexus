using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Directory;

public sealed record DepartmentItem(Guid Id, string Key, string Name, string? Description);

public sealed record TeamItem(Guid Id, Guid DepartmentId, string Name);

public sealed record CategoryItem(Guid Id, Guid DepartmentId, string Name);

/// <summary>
/// Departments, teams and categories that can be chosen. Every form and filter needs them and they change
/// rarely, so they are cached for ten minutes. Whoever changes them has to call
/// <see cref="ForgetAsync"/> after the change is saved. If Redis cannot be reached at that moment, or a
/// request read the old state just before, the old list is shown for ten minutes at most. Commands check
/// against the database, so nothing can be saved with a department that is gone.
/// </summary>
public sealed partial class ReferenceDataReader(
    HybridCache cache, IServiceScopeFactory scopeFactory, ILogger<ReferenceDataReader> logger)
{
    public ValueTask<List<DepartmentItem>> GetDepartmentsAsync(Guid organizationId, CancellationToken cancellationToken) =>
        LoadAsync(Key(organizationId, "departments"), (db, ct) => db.Departments
            .Where(d => d.OrganizationId == organizationId && d.IsActive)
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentItem(d.Id, d.Key, d.Name, d.Description))
            .ToListAsync(ct), cancellationToken);

    public ValueTask<List<TeamItem>> GetTeamsAsync(Guid organizationId, CancellationToken cancellationToken) =>
        LoadAsync(Key(organizationId, "teams"), (db, ct) => (
            from team in db.Teams
            join department in db.Departments on team.DepartmentId equals department.Id
            where department.OrganizationId == organizationId && department.IsActive && team.IsActive
            orderby team.Name
            select new TeamItem(team.Id, team.DepartmentId, team.Name)).ToListAsync(ct), cancellationToken);

    public ValueTask<List<CategoryItem>> GetCategoriesAsync(Guid organizationId, CancellationToken cancellationToken) =>
        LoadAsync(Key(organizationId, "categories"), (db, ct) => (
            from category in db.TicketCategories
            join department in db.Departments on category.DepartmentId equals department.Id
            where department.OrganizationId == organizationId && department.IsActive && category.IsActive
            orderby category.Name
            select new CategoryItem(category.Id, category.DepartmentId, category.Name)).ToListAsync(ct), cancellationToken);

    public async Task ForgetAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        foreach (var kind in new[] { "departments", "teams", "categories" })
        {
            try
            {
                await cache.RemoveAsync(Key(organizationId, kind), cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The change is saved by now, so it must not look as if it had failed.
                LogNotForgotten(logger, exception, kind);
            }
        }
    }

    private static string Key(Guid organizationId, string kind) => $"ref:{organizationId}:{kind}";

    /// <summary>
    /// Loads in a scope of its own, because concurrent requests share one load and the request that started
    /// it may be cancelled.
    /// </summary>
    private ValueTask<T> LoadAsync<T>(
        string key, Func<IApplicationDbContext, CancellationToken, Task<T>> load, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            key,
            async ct =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                return await load(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), ct);
            },
            cancellationToken: cancellationToken);

    [LoggerMessage(LogLevel.Warning, "The cached {Kind} could not be withdrawn. They may be out of date until they expire")]
    private static partial void LogNotForgotten(ILogger logger, Exception exception, string kind);
}
