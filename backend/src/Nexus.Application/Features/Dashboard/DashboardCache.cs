using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Dashboard;

/// <summary>
/// Keeps reports for a minute. The key names the tickets that the viewer can see, so people share a report
/// only when they would have been given the same one.
/// </summary>
public sealed class DashboardCache(HybridCache cache, IServiceScopeFactory scopeFactory)
{
    private static readonly HybridCacheEntryOptions Options = new()
    {
        Expiration = TimeSpan.FromSeconds(60),
        // Numbers are never withdrawn, they only expire, so an instance may keep them in memory as well.
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
        Flags = HybridCacheEntryFlags.None,
    };

    /// <param name="viewer">Whose tickets the report is about.</param>
    /// <param name="report">The name of the report.</param>
    /// <param name="period">The days it covers, or nothing for a report about the present.</param>
    /// <param name="load">
    /// Runs in a scope of its own, because concurrent requests share one load and the request that started
    /// it may be cancelled.
    /// </param>
    /// <param name="cancellationToken">Stops the waiting.</param>
    public ValueTask<T> GetAsync<T>(
        TicketViewer viewer,
        string report,
        DashboardPeriod? period,
        Func<IApplicationDbContext, CancellationToken, Task<T>> load,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            $"dash:{viewer.OrganizationId:N}:{viewer.Scope}:{report}:{period?.From:yyyyMMdd}-{period?.To:yyyyMMdd}",
            async ct =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                return await load(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), ct);
            },
            Options,
            cancellationToken: cancellationToken);
}
