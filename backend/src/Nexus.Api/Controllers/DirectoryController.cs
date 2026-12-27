using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Directory;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>The choices that ticket forms and filters offer.</summary>
[ApiController]
[Route("api/v1")]
public sealed class DirectoryController : ControllerBase
{
    /// <summary>Lists active departments.</summary>
    [HttpGet("departments")]
    [ProducesResponseType<IReadOnlyList<DepartmentChoice>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<DepartmentChoice>> GetDepartments(
        [FromServices] ReferenceDataHandler handler, CancellationToken cancellationToken) =>
        handler.GetDepartmentsAsync(User.GetUserId(), cancellationToken);

    /// <summary>Lists active teams, of one department when given.</summary>
    [HttpGet("teams")]
    [ProducesResponseType<IReadOnlyList<TeamItem>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<TeamItem>> GetTeams(
        [FromQuery] Guid? departmentId, [FromServices] ReferenceDataHandler handler, CancellationToken cancellationToken) =>
        handler.GetTeamsAsync(User.GetUserId(), departmentId, cancellationToken);

    /// <summary>Lists active ticket categories, of one department when given.</summary>
    [HttpGet("categories")]
    [ProducesResponseType<IReadOnlyList<CategoryItem>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<CategoryItem>> GetCategories(
        [FromQuery] Guid? departmentId, [FromServices] ReferenceDataHandler handler, CancellationToken cancellationToken) =>
        handler.GetCategoriesAsync(User.GetUserId(), departmentId, cancellationToken);

    /// <summary>Lists the tags in use on tickets the caller can see.</summary>
    [HttpGet("tags")]
    [HasPermission(Permissions.TicketsRead)]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<string>> GetTags([FromServices] ListTagsHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), cancellationToken);

    /// <summary>Lists the people a ticket can be assigned to.</summary>
    [HttpGet("assignees")]
    [HasPermission(Permissions.TicketsAssign)]
    [ProducesResponseType<IReadOnlyList<PersonReference>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<PersonReference>> GetAssignees(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? teamId,
        [FromServices] ListAssigneesHandler handler,
        CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), departmentId, teamId, cancellationToken);

    /// <summary>Finds people by name or email address, to open a ticket on their behalf.</summary>
    [HttpGet("requesters")]
    [HasPermission(Permissions.TicketsUpdate)]
    [ProducesResponseType<IReadOnlyList<RequesterReference>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<RequesterReference>> SearchRequesters(
        [FromQuery] RequesterSearch query, [FromServices] SearchRequestersHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Lists the people who asked the caller's departments for something, with the number of their tickets.</summary>
    [HttpGet("customers")]
    [HasPermission(Permissions.TicketsUpdate)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<CustomerItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<CustomerItem>> ListCustomers(
        [FromQuery] CustomerQuery query, [FromServices] ListCustomersHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);
}
