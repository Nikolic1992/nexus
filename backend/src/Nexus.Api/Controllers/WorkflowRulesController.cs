using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Automation;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// Rules that act on tickets by themselves. They run in the background, a few seconds after a person opened
/// a ticket or changed it so that the conditions begin to hold.
/// </summary>
[ApiController]
[Route("api/v1/workflow-rules")]
[HasPermission(Permissions.SlaManage)]
public sealed class WorkflowRulesController : ControllerBase
{
    /// <summary>Lists the rules, by default in the order in which they run.</summary>
    [HttpGet]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<WorkflowRuleItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<WorkflowRuleItem>> List(
        [FromQuery] WorkflowRuleQuery query, [FromServices] WorkflowRuleHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Returns one rule.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<WorkflowRuleItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<WorkflowRuleItem> Get(
        Guid id, [FromServices] WorkflowRuleHandler handler, CancellationToken cancellationToken) =>
        handler.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates a rule. It applies to what happens from now on.</summary>
    [HttpPost]
    [ProducesResponseType<WorkflowRuleItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<WorkflowRuleItem>> Create(
        WorkflowRuleRequest request, [FromServices] WorkflowRuleHandler handler, CancellationToken cancellationToken)
    {
        var created = await handler.CreateAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Replaces a rule. Needs the version that the change is based on.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<WorkflowRuleItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<WorkflowRuleItem> Replace(
        Guid id, WorkflowRuleRequest request, [FromServices] WorkflowRuleHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Deletes a rule together with the list of its runs. Tickets stay as they are.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id, [FromQuery] int version, [FromServices] WorkflowRuleHandler handler, CancellationToken cancellationToken)
    {
        await handler.DeleteAsync(User.GetUserId(), id, version, cancellationToken);
        return NoContent();
    }

    /// <summary>Lists what a rule did, newest first, with the reason when it could not do it.</summary>
    [HttpGet("{id:guid}/executions")]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<WorkflowExecutionItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<WorkflowExecutionItem>> ListExecutions(
        Guid id, [FromQuery] ActivityQuery query, [FromServices] WorkflowRuleHandler handler, CancellationToken cancellationToken) =>
        handler.ListExecutionsAsync(User.GetUserId(), id, query, cancellationToken);
}
