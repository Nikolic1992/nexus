using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Nexus.Api.Contracts;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Api;

public sealed class SystemStatusTests(NexusApiFactory factory)
{
    // Port 1 on loopback refuses connections immediately.
    private const string UnreachableRedis = "127.0.0.1:1";
    private const string UnreachableDatabase = "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=do-not-leak;Timeout=2";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Everything_is_healthy_when_dependencies_are_up()
    {
        using var client = factory.CreateClient();

        var status = await GetStatusAsync(client);

        Assert.Equal(HealthStatus.Healthy, status.Status);
        Assert.Equal(["cache", "database"], status.Components.Select(c => c.Name).Order());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready", Cancellation)).StatusCode);
    }

    [Fact]
    public async Task Losing_the_cache_degrades_the_api_but_keeps_it_in_rotation()
    {
        await using var degraded = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Redis", UnreachableRedis));
        using var client = degraded.CreateClient();

        var status = await GetStatusAsync(client);

        Assert.Equal(HealthStatus.Degraded, status.Status);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready", Cancellation)).StatusCode);
    }

    [Fact]
    public async Task Losing_the_database_fails_readiness_without_leaking_details()
    {
        await using var broken = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Database", UnreachableDatabase));
        using var client = broken.CreateClient();

        var started = Stopwatch.GetTimestamp();
        var body = await client.GetStringAsync("/api/v1/system/status", Cancellation);

        // Probes give up after a few seconds, so the answer must not wait for a retry policy.
        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(6));
        Assert.Contains("Unhealthy", body, StringComparison.Ordinal);
        Assert.DoesNotContain("do-not-leak", body, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live", Cancellation)).StatusCode);
    }

    private static async Task<SystemStatusResponse> GetStatusAsync(HttpClient client)
    {
        var status = await client.GetFromJsonAsync<SystemStatusResponse>("/api/v1/system/status", TestJson.Options, Cancellation);
        return Assert.IsType<SystemStatusResponse>(status);
    }
}
