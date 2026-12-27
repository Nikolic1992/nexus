using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// Departments with their numbers. Staff read about the ones they work in; the choices for forms come from
/// <see cref="DirectoryController"/>.
/// </summary>
[ApiController]
[Route("api/v1/departments")]
public sealed class DepartmentsController : ControllerBase
{
    /// <summary>Lists departments, also those that are no longer active.</summary>
    [HttpGet("overview")]
    [HasPermission(Permissions.TicketsUpdate)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<ManagedDepartment>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<ManagedDepartment>> List(
        [FromQuery] DepartmentListQuery query, [FromServices] DepartmentHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one department.</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.TicketsUpdate)]
    [ProducesResponseType<ManagedDepartment>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ManagedDepartment> Get(
        Guid id, [FromServices] DepartmentHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Says what deactivating a department would mean, and why it is not possible now.</summary>
    [HttpGet("{id:guid}/impact")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<DepartmentImpact>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<DepartmentImpact> GetImpact(
        Guid id, [FromServices] DepartmentHandler handler, CancellationToken cancellationToken) =>
        handler.GetImpactAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates a department.</summary>
    [HttpPost]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedDepartment>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ManagedDepartment>> Create(
        CreateDepartmentRequest request, [FromServices] DepartmentHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Changes a department. One with open tickets cannot be deactivated.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedDepartment>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ManagedDepartment> Replace(
        Guid id, DepartmentRequest request, [FromServices] DepartmentHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);
}
