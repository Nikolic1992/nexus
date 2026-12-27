using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Reports;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// Figures about the tickets of the departments the caller works in. docs/dashboard-metrics.md defines each of
/// them; what has the same name on the dashboard means the same.
/// </summary>
[ApiController]
[Route("api/v1/reports")]
[HasPermission(Permissions.ReportsRead)]
public sealed class ReportsController : ControllerBase
{
    /// <summary>Compares departments, teams or categories.</summary>
    [HttpGet("service")]
    [RejectUnknownQuery]
    [ProducesResponseType<ServiceReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<ServiceReport> GetService(
        [FromQuery] ServiceReportQuery query, [FromServices] ServiceReportHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Lists what each agent resolved in the period and has open now.</summary>
    [HttpGet("agents")]
    [RejectUnknownQuery]
    [ProducesResponseType<AgentReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<AgentReport> GetAgents(
        [FromQuery] AgentReportQuery query, [FromServices] AgentReportHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns the backlog and the SLA by hour, day, week or month.</summary>
    [HttpGet("trends")]
    [RejectUnknownQuery]
    [ProducesResponseType<TrendReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<TrendReport> GetTrends(
        [FromQuery] DashboardQuery query, [FromServices] TrendReportHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);
}
