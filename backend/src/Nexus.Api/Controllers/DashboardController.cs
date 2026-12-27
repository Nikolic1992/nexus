using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// Figures about the tickets the caller can see. docs/dashboard-metrics.md defines each of them.
/// </summary>
[ApiController]
[Route("api/v1/dashboard")]
[HasPermission(Permissions.TicketsRead)]
public sealed class DashboardController : ControllerBase
{
    /// <summary>Returns the key figures of the period and of the present.</summary>
    [HttpGet("summary")]
    [RejectUnknownQuery]
    [ProducesResponseType<DashboardSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<DashboardSummary> GetSummary(
        [FromQuery] DashboardQuery query, [FromServices] DashboardSummaryHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns created and resolved tickets and the resolution time by hour, day, week or month.</summary>
    [HttpGet("trends")]
    [RejectUnknownQuery]
    [ProducesResponseType<DashboardTrends>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<DashboardTrends> GetTrends(
        [FromQuery] DashboardQuery query, [FromServices] DashboardTrendsHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Divides the tickets opened in the period by status, priority and department.</summary>
    [HttpGet("breakdowns")]
    [RejectUnknownQuery]
    [ProducesResponseType<DashboardBreakdowns>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<DashboardBreakdowns> GetBreakdowns(
        [FromQuery] DashboardQuery query, [FromServices] DashboardBreakdownsHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns what each agent resolved in the period.</summary>
    [HttpGet("performance")]
    [HasPermission(Permissions.ReportsRead)]
    [RejectUnknownQuery]
    [ProducesResponseType<DashboardPerformance>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<DashboardPerformance> GetPerformance(
        [FromQuery] DashboardQuery query, [FromServices] DashboardPerformanceHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns the open tickets of each team in the caller's departments.</summary>
    [HttpGet("workload")]
    [RejectUnknownQuery]
    [ProducesResponseType<DashboardWorkload>(StatusCodes.Status200OK)]
    public Task<DashboardWorkload> GetWorkload(
        [FromServices] DashboardWorkloadHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), cancellationToken);

    /// <summary>Returns the latest events on tickets the caller can see.</summary>
    [HttpGet("activity")]
    [RejectUnknownQuery]
    [ProducesResponseType<IReadOnlyList<DashboardActivityItem>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<DashboardActivityItem>> GetActivity(
        [FromServices] DashboardActivityHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), cancellationToken);
}
