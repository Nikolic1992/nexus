using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Operations;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>What administrators can look into and put right.</summary>
[ApiController]
[Route("api/v1/admin")]
public sealed class AdminController : ControllerBase
{
    /// <summary>Lists who did what, newest first.</summary>
    /// <remarks>
    /// Only for roles that see the whole organisation, whoever has the permission. What happened to tickets
    /// appears a few seconds later. Entries cannot be changed or removed.
    /// </remarks>
    [HttpGet("audit-log")]
    [HasPermission(Permissions.AuditRead)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<AuditLogItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<PagedResult<AuditLogItem>> ListAuditLog(
        [FromQuery] AuditLogQuery query, [FromServices] ListAuditLogHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Lists background work that failed eight times and was put aside, the latest failure first.</summary>
    [HttpGet("failed-work")]
    [HasPermission(Permissions.OperationsManage)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<FailedWorkItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<FailedWorkItem>> ListFailedWork(
        [FromQuery] FailedWorkQuery query, [FromServices] FailedWorkHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Has failed work tried again, with all of its eight attempts.</summary>
    /// <remarks>It runs within seconds. Sending the same request twice does nothing twice.</remarks>
    [HttpPost("failed-work/retry")]
    [HasPermission(Permissions.OperationsManage)]
    [ProducesResponseType<RetryResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<RetryResult> RetryFailedWork(
        RetryFailedWorkRequest request, [FromServices] FailedWorkHandler handler, CancellationToken cancellationToken) =>
        handler.RetryAsync(User.GetUserId(), request, cancellationToken);

    /// <summary>Returns the settings of the organisation.</summary>
    [HttpGet("settings")]
    [HasPermission(Permissions.SettingsManage)]
    [ProducesResponseType<OrganizationSettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<OrganizationSettings> GetSettings(
        [FromServices] SettingsHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), cancellationToken);

    /// <summary>Changes the settings. Another time zone moves the deadlines of all open tickets.</summary>
    [HttpPut("settings")]
    [HasPermission(Permissions.SettingsManage)]
    [ProducesResponseType<OrganizationSettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<OrganizationSettings> ReplaceSettings(
        SettingsRequest request, [FromServices] SettingsHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), request, cancellationToken);
}
