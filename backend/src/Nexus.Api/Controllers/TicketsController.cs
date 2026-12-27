using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nexus.Api.Authorization;
using Nexus.Api.Contracts;
using Nexus.Api.Extensions;
using Nexus.Api.Filters;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

/// <summary>
/// The attributes check what a role may do at all. Whether it applies to this ticket is decided by the
/// handlers, which start from the tickets the caller can see.
/// </summary>
[ApiController]
[Route("api/v1/tickets")]
public sealed class TicketsController : ControllerBase
{
    private const string IdempotencyKey = "Idempotency-Key";

    /// <summary>Lists the tickets the caller can see.</summary>
    [HttpGet]
    [HasPermission(Permissions.TicketsRead)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<TicketListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<TicketListItem>> List(
        [FromQuery] TicketListQuery query, [FromServices] ListTicketsHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), query, cancellationToken);

    /// <summary>Exports every ticket that matches the filters of the list, as a CSV file.</summary>
    /// <remarks>
    /// The file is written while it is read from the database. When that fails half way, the connection is
    /// closed without completing the response, so that no client can take a part for the whole.
    /// </remarks>
    [HttpGet("export")]
    [HasPermission(Permissions.TicketsRead)]
    [EnableRateLimiting(RateLimiting.ExportsPolicy)]
    [RejectUnknownQuery]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, StreamedFileResult.Csv)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Export(
        [FromQuery] TicketExportQuery query, [FromServices] ExportTicketsHandler handler, CancellationToken cancellationToken) =>
        new StreamedFileResult(await handler.MatchingAsync(User.GetUserId(), query, cancellationToken));

    /// <summary>Exports the given tickets as a CSV file: one page of the list, or a selection.</summary>
    /// <remarks>Tickets that do not exist or that the caller cannot see are left out.</remarks>
    [HttpPost("export")]
    [HasPermission(Permissions.TicketsRead)]
    [EnableRateLimiting(RateLimiting.ExportsPolicy)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, StreamedFileResult.Csv)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ExportSelected(
        ExportTicketsRequest request, [FromServices] ExportTicketsHandler handler, CancellationToken cancellationToken) =>
        new StreamedFileResult(await handler.SelectedAsync(User.GetUserId(), request, cancellationToken));

    /// <summary>Changes the status, priority or placement of up to 500 tickets.</summary>
    /// <remarks>
    /// Needs the permission of the same change to one ticket. Each ticket is checked and saved by itself, so
    /// the answer is 200 even when some were refused; "failures" says which and why. Needs an
    /// Idempotency-Key: repeating the request with it completes the first attempt and changes nothing twice.
    /// </remarks>
    [HttpPost("bulk")]
    [HasPermission(Permissions.TicketsRead)]
    [EnableRateLimiting(RateLimiting.BulkPolicy)]
    [ProducesResponseType<BulkResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<BulkResult> ChangeMany(
        BulkTicketsRequest request,
        [FromHeader(Name = IdempotencyKey)] string? idempotencyKey,
        [FromServices] BulkTicketsHandler handler,
        CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), request, idempotencyKey, cancellationToken);

    /// <summary>Returns one ticket with everything its workspace shows.</summary>
    [HttpGet("{id:guid}", Name = nameof(GetTicket))]
    [HasPermission(Permissions.TicketsRead)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TicketDetail> GetTicket(
        Guid id, [FromServices] TicketReader reader, CancellationToken cancellationToken) =>
        reader.GetAsync(User.GetUserId(), id, cancellationToken);

    /// <summary>Creates a ticket.</summary>
    /// <remarks>Send the same Idempotency-Key when repeating a request, and only one ticket is created.</remarks>
    [HttpPost]
    [HasPermission(Permissions.TicketsCreate)]
    [EnableRateLimiting(RateLimiting.SubmissionsPolicy)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<TicketDetail>> Create(
        CreateTicketRequest request,
        [FromHeader(Name = IdempotencyKey)] string? idempotencyKey,
        [FromServices] CreateTicketHandler handler,
        CancellationToken cancellationToken)
    {
        var ticket = await handler.HandleAsync(User.GetUserId(), request, idempotencyKey, cancellationToken);
        return CreatedAtRoute(nameof(GetTicket), new { id = ticket.Id }, ticket);
    }

    /// <summary>Changes descriptive fields and the priority. Fields that are left out stay as they are.</summary>
    [HttpPatch("{id:guid}")]
    [HasPermission(Permissions.TicketsUpdate)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<TicketDetail> Update(
        Guid id, UpdateTicketRequest request, [FromServices] UpdateTicketHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Assigns the ticket or transfers it to another team or department.</summary>
    /// <remarks>Answers 204 when the ticket moved to a department whose tickets the caller cannot see.</remarks>
    [HttpPost("{id:guid}/assign")]
    [HasPermission(Permissions.TicketsAssign)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetail>> Assign(
        Guid id, AssignTicketRequest request, [FromServices] AssignTicketHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(User.GetUserId(), id, request, cancellationToken) is { } ticket ? ticket : NoContent();

    /// <summary>Moves the ticket to another status. The ticket lists the statuses that are possible.</summary>
    /// <remarks>Needs tickets.close to close, tickets.reopen to reopen, and tickets.update otherwise.</remarks>
    [HttpPost("{id:guid}/status")]
    [HasPermission(Permissions.TicketsRead)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<TicketDetail> ChangeStatus(
        Guid id,
        ChangeTicketStatusRequest request,
        [FromServices] ChangeTicketStatusHandler handler,
        CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Deletes the ticket. It disappears for everyone; its history is kept in the database.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.TicketsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id, [FromQuery] int version, [FromServices] DeleteTicketHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(User.GetUserId(), id, version, cancellationToken);
        return NoContent();
    }

    /// <summary>Lists replies, newest first. Internal notes appear only for the department that handles the ticket.</summary>
    [HttpGet("{id:guid}/comments")]
    [HasPermission(Permissions.TicketsRead)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<TicketCommentItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<TicketCommentItem>> ListComments(
        Guid id, [FromQuery] ActivityQuery query, [FromServices] ListCommentsHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), id, query, cancellationToken);

    /// <summary>Finds people who can read internal notes on this ticket, to mention them in one.</summary>
    [HttpGet("{id:guid}/colleagues")]
    [HasPermission(Permissions.TicketsRead)]
    [RejectUnknownQuery]
    [ProducesResponseType<IReadOnlyList<PersonReference>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<PersonReference>> SearchColleagues(
        Guid id, [FromQuery] ColleagueSearch query, [FromServices] SearchColleaguesHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), id, query, cancellationToken);

    /// <summary>Adds a public reply or an internal note.</summary>
    /// <remarks>Send the same Idempotency-Key when repeating a request, and the message is added once.</remarks>
    [HttpPost("{id:guid}/comments")]
    [HasPermission(Permissions.TicketsRead)]
    [EnableRateLimiting(RateLimiting.SubmissionsPolicy)]
    [ProducesResponseType<TicketCommentItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<TicketCommentItem>> AddComment(
        Guid id,
        AddCommentRequest request,
        [FromHeader(Name = IdempotencyKey)] string? idempotencyKey,
        [FromServices] AddCommentHandler handler,
        CancellationToken cancellationToken)
    {
        var comment = await handler.HandleAsync(User.GetUserId(), id, request, idempotencyKey, cancellationToken);
        return CreatedAtAction(nameof(ListComments), new { id }, comment);
    }

    /// <summary>Lists what happened to the ticket, newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [HasPermission(Permissions.TicketsRead)]
    [RejectUnknownQuery]
    [ProducesResponseType<PagedResult<TicketHistoryItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<TicketHistoryItem>> ListHistory(
        Guid id, [FromQuery] ActivityQuery query, [FromServices] ListHistoryHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), id, query, cancellationToken);

    /// <summary>Starts watching. Has no effect when already watching.</summary>
    [HttpPut("{id:guid}/watch")]
    [HasPermission(Permissions.TicketsRead)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Watch(
        Guid id, [FromServices] WatchTicketHandler handler, CancellationToken cancellationToken)
    {
        await handler.WatchAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }

    /// <summary>Stops watching.</summary>
    [HttpDelete("{id:guid}/watch")]
    [HasPermission(Permissions.TicketsRead)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unwatch(
        Guid id, [FromServices] WatchTicketHandler handler, CancellationToken cancellationToken)
    {
        await handler.UnwatchAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }

    /// <summary>Links another ticket, given by its number.</summary>
    [HttpPost("{id:guid}/related")]
    [HasPermission(Permissions.TicketsUpdate)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TicketDetail> AddRelated(
        Guid id, AddRelatedTicketRequest request, [FromServices] RelatedTicketHandler handler, CancellationToken cancellationToken) =>
        handler.AddAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Removes the link between two tickets.</summary>
    [HttpDelete("{id:guid}/related/{relatedId:guid}")]
    [HasPermission(Permissions.TicketsUpdate)]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TicketDetail> RemoveRelated(
        Guid id, Guid relatedId, [FromServices] RelatedTicketHandler handler, CancellationToken cancellationToken) =>
        handler.RemoveAsync(User.GetUserId(), id, relatedId, cancellationToken);
}
