using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Nexus.Api.Contracts;

namespace Nexus.Api.Controllers;

[ApiController]
[Route("api/v1/system")]
public sealed class SystemController(HealthCheckService healthCheckService, TimeProvider timeProvider) : ControllerBase
{
    private static readonly string Version =
        typeof(SystemController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "unknown";

    /// <summary>Reports the state of the platform and each dependency.</summary>
    /// <remarks>
    /// Always returns 200 when the API can answer: the body carries the verdict.
    /// Load balancers should probe /health/ready, which returns 503 when unhealthy.
    /// </remarks>
    [HttpGet("status")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<SystemStatusResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SystemStatusResponse>> GetStatus(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(cancellationToken);

        // Exceptions and descriptions stay in the logs: this endpoint is public.
        var components = report.Entries
            .Select(e => new ComponentStatusResponse(e.Key, e.Value.Status, Math.Round(e.Value.Duration.TotalMilliseconds, 1)))
            .ToList();

        return new SystemStatusResponse(report.Status, Version, timeProvider.GetUtcNow(), components);
    }
}
