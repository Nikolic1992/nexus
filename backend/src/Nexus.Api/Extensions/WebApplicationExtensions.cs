using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Nexus.Api.Authorization;
using Nexus.Api.Middleware;
using Nexus.Infrastructure;
using Nexus.Infrastructure.Persistence;
using Serilog;
using Serilog.Events;

namespace Nexus.Api.Extensions;

public static class WebApplicationExtensions
{
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        app.UseForwardedHeaders();

        // Before logging, so every later entry and error response carries the identifier.
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<SecurityHeadersMiddleware>();

        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = (context, _, exception) => exception switch
            {
                not null => LogEventLevel.Error,
                _ when context.Response.StatusCode >= 500 => LogEventLevel.Error,
                _ when context.Request.Path.StartsWithSegments("/health") => LogEventLevel.Debug,
                _ => LogEventLevel.Information,
            };
            options.EnrichDiagnosticContext = (diagnostics, context) =>
            {
                if (context.User.FindFirstValue(NexusClaims.Subject) is { } userId)
                {
                    diagnostics.Set("UserId", userId);
                }
            };
        });

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        // Every endpoint needs a signed-in user unless it says [AllowAnonymous], so forgetting an
        // attribute closes an endpoint instead of opening it.
        app.MapControllers().RequireAuthorization();
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(DependencyInjection.ReadinessTag),
        });

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "NEXUS API v1"));
        }

        return app;
    }

    /// <summary>
    /// Handles "--migrate" and "--seed", returning true when the process should exit instead of serving.
    /// Schema changes are an explicit deployment step, never a side effect of an instance starting.
    /// </summary>
    public static async Task<bool> TryRunDatabaseCommandAsync(this WebApplication app, string[] args)
    {
        var migrate = args.Contains("--migrate");
        var seed = args.Contains("--seed");

        if (!migrate && !seed)
        {
            return false;
        }

        await using var scope = app.Services.CreateAsyncScope();

        if (migrate)
        {
            await scope.ServiceProvider.GetRequiredService<NexusDbContext>().Database.MigrateAsync();
        }

        if (seed)
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(CancellationToken.None);
        }

        Log.Information("Database command finished (migrate: {Migrate}, seed: {Seed})", migrate, seed);
        return true;
    }
}
