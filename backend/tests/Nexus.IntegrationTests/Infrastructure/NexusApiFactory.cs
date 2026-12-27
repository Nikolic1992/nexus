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

    public string AttachmentFolder { get; } = Directory.CreateTempSubdirectory("nexus-test-").FullName;

    public static string RedisConnectionString => Require("Redis");

    /// <summary>
    /// The base class records every client and derived host in a plain list. Tests run in parallel, and two
    /// additions at the same moment break it, which shows only when the run ends.
    /// </summary>
    internal static Lock Registration { get; } = new();

    public new HttpClient CreateClient() => CreateClient(ClientOptions);

    public new HttpClient CreateClient(WebApplicationFactoryClientOptions options)
    {
        lock (Registration)
        {
            return base.CreateClient(options);
        }
    }

    public new WebApplicationFactory<Program> WithWebHostBuilder(Action<IWebHostBuilder> configuration)
    {
        lock (Registration)
        {
            return base.WithWebHostBuilder(configuration);
        }
    }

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
        Directory.Delete(AttachmentFolder, recursive: true);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", DatabaseConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", RedisConnectionString);
        builder.UseSetting("Auth:SigningKey", SigningKey);
        builder.UseSetting("FileStorage:RootPath", AttachmentFolder);

        // Every test shares one address, and some act faster than any person, so the limits are raised here and
        // have tests of their own.
        builder.UseSetting("RateLimiting:CredentialAttemptsPerMinute", "100000");
        builder.UseSetting("RateLimiting:SubmissionsPerMinute", "100000");
        builder.UseSetting("RateLimiting:UploadsPerMinute", "100000");

        // Tests that are about the background jobs start them themselves, so that nothing changes under the others.
        builder.UseSetting("Automation:Enabled", "false");

        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly));
    }

    private static string Require(string name) => Settings.GetConnectionString(name)
        ?? throw new InvalidOperationException(
            $"Integration tests need ConnectionStrings:{name}. Run scripts/setup.ps1 and start the infrastructure.");
}
