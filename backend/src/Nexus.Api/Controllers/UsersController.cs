using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// The people of the organisation, for administrators. Accounts are not created here: people register
/// themselves as requesters and are given a role afterwards.
/// </summary>
[ApiController]
[Route("api/v1/users")]
[HasPermission(Permissions.UsersManage)]
public sealed class UsersController : ControllerBase
{
    /// <summary>Lists people with their role and teams.</summary>
    [HttpGet]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<UserItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public Task<PagedResult<UserItem>> List(
        [FromQuery] UserQuery query, [FromServices] UserHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one person.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<UserItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<UserItem> Get(
        Guid id, [FromServices] UserHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Says what hangs on somebody, before they are deactivated or lose their role.</summary>
    [HttpGet("{id:guid}/impact")]
    [ProducesResponseType<UserImpact>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<UserImpact> GetImpact(
        Guid id, [FromServices] UserHandler handler, CancellationToken cancellationToken) =>
        handler.GetImpactAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Gives somebody a role, and activates or deactivates them. Takes effect with their next request.</summary>
    /// <remarks>
    /// Refused for oneself, and for somebody who has more access than the caller. Deactivating ends all of
    /// their sessions, and their open tickets go back to the teams. A Requester leaves all teams.
    /// </remarks>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<UserItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<UserItem> Replace(
        Guid id, UserRequest request, [FromServices] UserHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);
}
