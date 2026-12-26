using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;
using Npgsql;

[assembly: AssemblyFixture(typeof(NexusApiFactory))]

namespace Nexus.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API against real PostgreSQL and Redis. Each run creates its own database on the
/// configured server and drops it afterwards, so development data is never touched.
/// </summary>
public sealed class NexusApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly IConfiguration Settings = new ConfigurationBuilder()
        .AddUserSecrets<Program>()
        .AddEnvironmentVariables()
        .Build();

    public string DatabaseConnectionString { get; } = new NpgsqlConnectionStringBuilder(Require("Database"))
    {
        Database = $"nexus_test_{Guid.NewGuid():N}",
    }.ConnectionString;

    public static string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static string RedisConnectionString => Require("Redis");

    public async ValueTask InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NexusDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(CancellationToken.None);
    }

    public override async ValueTask DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<NexusDbContext>().Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", DatabaseConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", RedisConnectionString);
        builder.UseSetting("Auth:SigningKey", SigningKey);

        // Every test shares one address, so the limit is raised here and has a test of its own.
        builder.UseSetting("RateLimiting:CredentialAttemptsPerMinute", "100000");

        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly));
    }

    private static string Require(string name) => Settings.GetConnectionString(name)
        ?? throw new InvalidOperationException(
            $"Integration tests need ConnectionStrings:{name}. Run scripts/setup.ps1 and start the infrastructure.");
}
