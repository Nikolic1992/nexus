using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Application.Features.Administration;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// The five roles and what each may do.
/// </summary>
[ApiController]
[Route("api/v1/roles")]
[HasPermission(Permissions.UsersManage)]
public sealed class RolesController : ControllerBase
{
    /// <summary>Lists the roles, from the most access to the least.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RoleItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<IReadOnlyList<RoleItem>> List(
        [FromServices] RoleHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), cancellationToken);

    /// <summary>Replaces the permissions of a role. Takes effect with the next request of everybody who has it.</summary>
    /// <remarks>
    /// Nobody changes a role they have themselves, or gives one a permission they do not have. SuperAdmin
    /// cannot be changed.
    /// </remarks>
    [HttpPut("{name}")]
    [HasPermission(Permissions.SettingsManage)]
    [ProducesResponseType<RoleItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<RoleItem> Replace(
        string name, RoleRequest request, [FromServices] RoleHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), name, request, cancellationToken);
}
