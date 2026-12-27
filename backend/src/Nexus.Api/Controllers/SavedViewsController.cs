using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Application.Features.SavedViews;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>The caller's own named filters for the ticket list. Views of others give 404.</summary>
[ApiController]
[Route("api/v1/saved-views")]
[HasPermission(Permissions.TicketsRead)]
public sealed class SavedViewsController : ControllerBase
{
    /// <summary>Lists the caller's views by name.</summary>
    /// <remarks>A view whose filters are no longer valid has null for them.</remarks>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SavedViewItem>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<SavedViewItem>> List(
        [FromServices] SavedViewHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), cancellationToken);

    /// <summary>Keeps filters under a name.</summary>
    [HttpPost]
    [ProducesResponseType<SavedViewItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SavedViewItem>> Create(
        SavedViewRequest request, [FromServices] SavedViewHandler handler, CancellationToken cancellationToken) =>
        CreatedAtAction(nameof(List), await handler.CreateAsync(User.GetUserId(), request, cancellationToken));

    /// <summary>Replaces the name, the filters and the order.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<SavedViewItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<SavedViewItem> Replace(
        Guid id, SavedViewRequest request, [FromServices] SavedViewHandler handler, CancellationToken cancellationToken) =>
        handler.ReplaceAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Deletes a view. The tickets stay as they are.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id, [FromServices] SavedViewHandler handler, CancellationToken cancellationToken)
    {
        await handler.DeleteAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }
}
