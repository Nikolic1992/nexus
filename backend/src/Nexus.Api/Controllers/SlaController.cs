using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// SLA policies and the working hours they are measured in. Every change is applied to the open tickets of
/// the organisation in the same transaction. Working time that a ticket has already used stays used.
/// </summary>
[ApiController]
[Route("api/v1/sla")]
[HasPermission(Permissions.SlaManage)]
public sealed class SlaController : ControllerBase
{
    /// <summary>Lists the policies.</summary>
    [HttpGet("policies")]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<SlaPolicyItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<SlaPolicyItem>> ListPolicies(
        [FromQuery] SlaPolicyQuery query, [FromServices] SlaPolicyHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one policy.</summary>
    [HttpGet("policies/{id:guid}")]
    [ProducesResponseType<SlaPolicyItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<SlaPolicyItem> GetPolicy(
        Guid id, [FromServices] SlaPolicyHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates a policy. A department has at most one, and one without a department covers the rest.</summary>
    [HttpPost("policies")]
    [ProducesResponseType<SlaPolicyItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SlaPolicyItem>> CreatePolicy(
        SlaPolicyRequest request, [FromServices] SlaPolicyHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(GetPolicy), new { id = created.Id }, created);
    }

    /// <summary>Replaces a policy. Needs the version that the change is based on.</summary>
    [HttpPut("policies/{id:guid}")]
    [ProducesResponseType<SlaPolicyItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<SlaPolicyItem> ReplacePolicy(
        Guid id, SlaPolicyRequest request, [FromServices] SlaPolicyHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Deletes a policy. Its tickets go over to the general policy, or are no longer measured.</summary>
    [HttpDelete("policies/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeletePolicy(
        Guid id, [FromQuery] int version, [FromServices] SlaPolicyHandler handler, CancellationToken cancellationToken)
    {
        await handler.DeleteAsync(User.GetUserId(), id, version, cancellationToken);
        return NoContent();
    }

    /// <summary>Lists the business hours with their holidays.</summary>
    [HttpGet("business-hours")]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<BusinessHoursItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<BusinessHoursItem>> ListBusinessHours(
        [FromQuery] BusinessHoursQuery query, [FromServices] BusinessHoursHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns business hours with their holidays.</summary>
    [HttpGet("business-hours/{id:guid}")]
    [ProducesResponseType<BusinessHoursItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<BusinessHoursItem> GetBusinessHours(
        Guid id, [FromServices] BusinessHoursHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates business hours.</summary>
    [HttpPost("business-hours")]
    [ProducesResponseType<BusinessHoursItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BusinessHoursItem>> CreateBusinessHours(
        BusinessHoursRequest request, [FromServices] BusinessHoursHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(GetBusinessHours), new { id = created.Id }, created);
    }

    /// <summary>Replaces the name and the weekly hours. The holidays stay.</summary>
    [HttpPut("business-hours/{id:guid}")]
    [ProducesResponseType<BusinessHoursItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<BusinessHoursItem> ReplaceBusinessHours(
        Guid id, BusinessHoursRequest request, [FromServices] BusinessHoursHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Deletes business hours that no policy uses.</summary>
    [HttpDelete("business-hours/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> DeleteBusinessHours(
        Guid id, [FromQuery] int version, [FromServices] BusinessHoursHandler handler, CancellationToken cancellationToken)
    {
        await handler.DeleteAsync(User.GetUserId(), id, version, cancellationToken);
        return NoContent();
    }

    /// <summary>Adds a holiday. No work begins on that day.</summary>
    [HttpPost("business-hours/{id:guid}/holidays")]
    [ProducesResponseType<BusinessHoursItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<BusinessHoursItem> AddHoliday(
        Guid id, HolidayRequest request, [FromServices] BusinessHoursHandler handler, CancellationToken cancellationToken) =>
        handler.AddHolidayAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Removes a holiday.</summary>
    [HttpDelete("business-hours/{id:guid}/holidays/{holidayId:guid}")]
    [ProducesResponseType<BusinessHoursItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<BusinessHoursItem> RemoveHoliday(
        Guid id,
        Guid holidayId,
        [FromQuery] int version,
        [FromServices] BusinessHoursHandler handler,
        CancellationToken cancellationToken) =>
        handler.RemoveHolidayAsync(User.GetUserId(), id, holidayId, version, cancellationToken);
}
