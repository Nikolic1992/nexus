using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// The ticket categories of each department.
/// </summary>
[ApiController]
[Route("api/v1/categories")]
public sealed class CategoriesController : ControllerBase
{
    /// <summary>Lists categories, also those that are no longer active.</summary>
    [HttpGet("overview")]
    [HasPermission(Permissions.DepartmentsManage)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<ManagedCategory>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<PagedResult<ManagedCategory>> List(
        [FromQuery] CategoryListQuery query, [FromServices] CategoryHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one category.</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedCategory>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ManagedCategory> Get(
        Guid id, [FromServices] CategoryHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Says what deactivating a category would mean.</summary>
    [HttpGet("{id:guid}/impact")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<CategoryImpact>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CategoryImpact> GetImpact(
        Guid id, [FromServices] CategoryHandler handler, CancellationToken cancellationToken) =>
        handler.GetImpactAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates a category in a department. It stays there.</summary>
    [HttpPost]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedCategory>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ManagedCategory>> Create(
        CreateInDepartmentRequest request, [FromServices] CategoryHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Changes a category. Tickets keep one that is no longer active.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedCategory>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ManagedCategory> Replace(
        Guid id, NameAndStateRequest request, [FromServices] CategoryHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);
}
