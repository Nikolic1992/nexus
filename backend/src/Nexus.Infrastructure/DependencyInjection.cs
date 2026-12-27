using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Infrastructure.Automation;
using Nexus.Infrastructure.Caching;
using Nexus.Infrastructure.Files;
using Nexus.Infrastructure.Identity;
using Nexus.Infrastructure.Messaging;
using Nexus.Infrastructure.Persistence;
using StackExchange.Redis;

namespace Nexus.Infrastructure;

public static class DependencyInjection
{
    public const string ReadinessTag = "ready";

    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddPersistence(configuration.GetRequiredConnectionString("Database"));
        services.AddCaching(configuration.GetRequiredConnectionString("Redis"));
        services.AddIdentityServices(configuration);
        services.AddFileStorage(configuration);
        services.AddAutomation(configuration);

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", HealthStatus.Unhealthy, [ReadinessTag], ProbeTimeout)
            .AddCheck<RedisHealthCheck>("cache", HealthStatus.Degraded, [ReadinessTag], ProbeTimeout);

        return services;
    }

    private static void AddPersistence(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton<AuditTimestampInterceptor>();
        services.AddSingleton<TicketOutboxInterceptor>();
        services.AddSingleton<TicketAutomationInterceptor>();

        services.AddDbContext<NexusDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsHistoryTable(NexusDbContext.MigrationsHistoryTable, NexusDbContext.Schema)
                .EnableRetryOnFailure(maxRetryCount: 3)
                // The default, stated so that EF Core does not warn about queries with two small collections.
                .UseQuerySplittingBehavior(QuerySplittingBehavior.SingleQuery))
            .UseSnakeCaseNamingConvention()
            // The context leaves out Identity tables on purpose; EF Core would mention each one at every start.
            .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.MappedEntityTypeIgnoredWarning))
            .AddInterceptors(
                provider.GetRequiredService<AuditTimestampInterceptor>(),
                provider.GetRequiredService<TicketOutboxInterceptor>(),
                provider.GetRequiredService<TicketAutomationInterceptor>()));

        services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<NexusDbContext>());
        services.AddScoped<IIdempotentExecutor, IdempotentExecutor>();
        services.AddScoped<ITicketSql, TicketSql>();
        services.AddSingleton<IArticleSql, ArticleSql>();
        services.AddScoped<IAutomationSql, AutomationSql>();
        services.AddScoped<IQueueSql, QueueSql>();
        services.AddScoped<IAdministrationSql, AdministrationSql>();
        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<DemoDataSeeder>();
    }

    private static void AddAutomation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AutomationOptions>()
            .Bind(configuration.GetSection(AutomationOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<CleanupOptions>()
            .Bind(configuration.GetSection(CleanupOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<CleanupJob>();

        // Apart from each other, so that a long queue in one does not make the others late.
        services.AddHostedService<AutomationWorker>();
        services.AddHostedService<OutboxWorker>();
        services.AddHostedService<CleanupWorker>();
    }

    private static void AddFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .PostConfigure<IHostEnvironment>((options, environment) =>
            {
                if (options.RootPath.Length == 0 && environment.IsDevelopment())
                {
                    options.RootPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "nexus-dev", "attachments");
                }
            })
            .Validate(
                options => Path.IsPathFullyQualified(options.RootPath),
                "FileStorage:RootPath must be an absolute path to a folder that survives a restart. " +
                "Set the FileStorage__RootPath environment variable.")
            .ValidateOnStart();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
    }

    private static void AddIdentityServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => options.HasUsableSigningKey(),
                $"Auth:SigningKey must be Base64 for at least {AuthOptions.SigningKeyMinBytes} random bytes. Run scripts/setup.ps1 " +
                "for local development, or set the Auth__SigningKey environment variable.")
            .ValidateOnStart();
        services.AddOptions<SeedOptions>().Bind(configuration.GetSection(SeedOptions.SectionName));

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // The user name is the email address, which has already been validated as one.
                options.User.AllowedUserNameCharacters = "";

                options.Password.RequiredLength = PasswordPolicy.MinLength;
                options.Password.RequiredUniqueChars = 4;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<NexusDbContext>();

        // OWASP's current minimum for PBKDF2 with SHA-512. Identity's default is 100,000.
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);

        services.AddSingleton<AccessTokenIssuer>();
        services.AddSingleton<IUserAccessReader, UserAccessReader>();
        services.AddScoped<ISessionService, SessionService>();
    }

    private static void AddCaching(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton<RedisOutageLog>();
        services.AddSingleton<IConnectionMultiplexer>(provider =>
        {
            var options = ConfigurationOptions.Parse(connectionString);

            // The API must start, and keep serving from the database, while Redis is down.
            options.AbortOnConnectFail = false;
            // The first caller waits for the initial attempt; reconnection then continues in the background.
            options.ConnectRetry = 1;
            options.ConnectTimeout = 2_000;
            options.AsyncTimeout = 1_000;
            options.BacklogPolicy = BacklogPolicy.FailFast;

            var redis = ConnectionMultiplexer.Connect(options);
            provider.GetRequiredService<RedisOutageLog>().Watch(redis);
            return redis;
        });

        services.AddStackExchangeRedisCache(_ => { });
        services.AddOptions<RedisCacheOptions>().Configure<IConnectionMultiplexer>((options, redis) =>
        {
            options.InstanceName = "nexus:";
            options.ConnectionMultiplexerFactory = () => Task.FromResult(redis);
        });

        // Concurrent misses for one key are collapsed into a single load. Only Redis keeps the values: a copy
        // in the memory of each instance could not be withdrawn from the others when something changes.
        services.AddHybridCache(options => options.DefaultEntryOptions = new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromMinutes(10),
            Flags = HybridCacheEntryFlags.DisableLocalCache,
        });
    }

    private static string GetRequiredConnectionString(this IConfiguration configuration, string name)
    {
        var value = configuration.GetConnectionString(name);

        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException(
                $"Connection string '{name}' is not configured. Run scripts/setup.ps1 for local development, " +
                $"or set the ConnectionStrings__{name} environment variable.")
            : value;
    }
}
