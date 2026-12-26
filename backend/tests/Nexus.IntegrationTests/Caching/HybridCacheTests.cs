using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Caching;

public sealed class HybridCacheTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_value_cached_by_one_instance_is_served_to_another_through_redis()
    {
        await using var secondInstance = factory.WithWebHostBuilder(_ => { });
        var first = factory.Services.GetRequiredService<HybridCache>();
        var second = secondInstance.Services.GetRequiredService<HybridCache>();
        Assert.NotSame(first, second);

        var key = $"test:{Guid.NewGuid():N}";

        // SetAsync completes after the Redis write; GetOrCreateAsync performs that write in the background.
        await first.SetAsync(key, "from-first", cancellationToken: Cancellation);
        var value = await second.GetOrCreateAsync(key, _ => ValueTask.FromResult("from-second"), cancellationToken: Cancellation);
        await first.RemoveAsync(key, Cancellation);

        Assert.Equal("from-first", value);
    }

    [Fact]
    public async Task Reads_fall_through_to_the_source_when_redis_is_down()
    {
        await using var offline = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1"));
        var cache = offline.Services.GetRequiredService<HybridCache>();

        var value = await cache.GetOrCreateAsync(
            $"test:{Guid.NewGuid():N}", _ => ValueTask.FromResult("from-source"), cancellationToken: Cancellation);

        Assert.Equal("from-source", value);
    }
}
