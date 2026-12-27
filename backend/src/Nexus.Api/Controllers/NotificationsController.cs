using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Notifications;

namespace Nexus.Api.Controllers;

/// <summary>
/// What the caller has been told about tickets. Always their own, and only about tickets they can still see.
/// </summary>
[ApiController]
[Route("api/v1/notifications")]
public sealed class NotificationsController : ControllerBase
{
    /// <summary>Lists notifications, newest first.</summary>
    [HttpGet]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<NotificationItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<NotificationItem>> List(
        [FromQuery] NotificationQuery query, [FromServices] NotificationHandler handler, CancellationToken cancellationToken) =>
        handler.ListAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Counts what has not been read, up to 99.</summary>
    [HttpGet("unread-count")]
    [ProducesResponseType<UnreadCount>(StatusCodes.Status200OK)]
    public Task<UnreadCount> CountUnread(
        [FromServices] NotificationHandler handler, CancellationToken cancellationToken) =>
        handler.CountUnreadAsync(User.GetUserId(), cancellationToken);

    /// <summary>Marks one as read.</summary>
    [HttpPost("{id:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(
        Guid id, [FromServices] NotificationHandler handler, CancellationToken cancellationToken)
    {
        await handler.MarkReadAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }

    /// <summary>Marks everything as read that arrived up to a moment.</summary>
    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> MarkAllRead(
        MarkAllReadRequest request, [FromServices] NotificationHandler handler, CancellationToken cancellationToken)
    {
        await handler.MarkAllReadAsync(User.GetUserId(), request, cancellationToken);
        return NoContent();
    }

    /// <summary>Lists the kinds of notification the caller can get, and whether they want them.</summary>
    [HttpGet("preferences")]
    [ProducesResponseType<IReadOnlyList<NotificationPreferenceItem>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<NotificationPreferenceItem>> GetPreferences(
        [FromServices] NotificationHandler handler, CancellationToken cancellationToken) =>
        handler.GetPreferencesAsync(User.GetUserId(), cancellationToken);

    /// <summary>Saves which kinds the caller does not want. Applies to what happens from now on.</summary>
    [HttpPut("preferences")]
    [ProducesResponseType<IReadOnlyList<NotificationPreferenceItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<NotificationPreferenceItem>> SavePreferences(
        NotificationPreferencesRequest request, [FromServices] NotificationHandler handler, CancellationToken cancellationToken) =>
        handler.SavePreferencesAsync(User.GetUserId(), request, cancellationToken);
}
