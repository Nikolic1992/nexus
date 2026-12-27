using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Administration;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// Teams and who is in them. Membership decides which tickets an agent or manager sees.
/// </summary>
[ApiController]
[Route("api/v1/teams")]
public sealed class TeamsController : ControllerBase
{
    /// <summary>Lists teams, also those that are no longer active.</summary>
    [HttpGet("overview")]
    [HasPermission(Permissions.TicketsUpdate)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<ManagedTeam>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<ManagedTeam>> List(
        [FromQuery] TeamListQuery query, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one team.</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.TicketsUpdate)]
    [ProducesResponseType<ManagedTeam>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ManagedTeam> Get(
        Guid id, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Says what deactivating a team would mean, and why it is not possible now.</summary>
    [HttpGet("{id:guid}/impact")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<TeamImpact>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TeamImpact> GetImpact(
        Guid id, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.GetImpactAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates a team in a department. It stays there.</summary>
    [HttpPost]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedTeam>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ManagedTeam>> Create(
        CreateInDepartmentRequest request, [FromServices] TeamHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Changes a team. One with open tickets cannot be deactivated.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedTeam>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ManagedTeam> Replace(
        Guid id, NameAndStateRequest request, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Lists the members of a team.</summary>
    [HttpGet("{id:guid}/members")]
    [HasPermission(Permissions.TicketsUpdate)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<TeamMemberItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<TeamMemberItem>> ListMembers(
        Guid id, [FromQuery] TeamMemberQuery query, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.ListMembersAsync(User.GetUserId(), id, query, cancellationToken);

    /// <summary>Says what it would mean if somebody left the team.</summary>
    [HttpGet("{id:guid}/members/{userId:guid}/impact")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<MemberImpact>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<MemberImpact> GetMemberImpact(
        Guid id, Guid userId, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.GetMemberImpactAsync(User.GetUserId(), id, userId, cancellationToken);

    /// <summary>Adds somebody to a team. From then on they see the tickets of its department.</summary>
    [HttpPut("{id:guid}/members/{userId:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedTeam>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ManagedTeam> AddMember(
        Guid id, Guid userId, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.AddMemberAsync(User.GetUserId(), id, userId, cancellationToken);

    /// <summary>Removes somebody from a team. Open tickets that they can no longer see stay with the team.</summary>
    [HttpDelete("{id:guid}/members/{userId:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    [ProducesResponseType<ManagedTeam>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ManagedTeam> RemoveMember(
        Guid id, Guid userId, [FromServices] TeamHandler handler, CancellationToken cancellationToken) =>
        handler.RemoveMemberAsync(User.GetUserId(), id, userId, cancellationToken);
}
