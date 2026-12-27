using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nexus.Api.Authorization;
using Nexus.Api.Contracts;
using Nexus.Api.Extensions;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class AttachmentsController : ControllerBase
{
    /// <summary>Room for the multipart headers around the largest file.</summary>
    private const int MaxRequestBytes = AttachmentInspector.MaxBytes + (64 * 1024);

    /// <summary>Attaches a file to a ticket. Open to everyone who can reply to it.</summary>
    [HttpPost("tickets/{ticketId:guid}/attachments")]
    [HasPermission(Permissions.TicketsRead)]
    [EnableRateLimiting(RateLimiting.UploadsPolicy)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<TicketAttachmentItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<TicketAttachmentItem>> Upload(
        Guid ticketId,
        [FromForm] AttachmentForm form,
        [FromServices] UploadAttachmentHandler handler,
        CancellationToken cancellationToken)
    {
        if (form.File is not { } file)
        {
            throw new RequestValidationException("file", "Choose a file.");
        }

        await using var content = file.OpenReadStream();
        var attachment = await handler.HandleAsync(
            User.GetUserId(),
            ticketId,
            new AttachmentUpload(file.FileName, file.Length, content, form.CommentId, form.IsInternal),
            cancellationToken);
        return CreatedAtAction(nameof(Download), new { id = attachment.Id }, attachment);
    }

    /// <summary>Downloads a file.</summary>
    [HttpGet("attachments/{id:guid}")]
    [HasPermission(Permissions.TicketsRead)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "application/octet-stream")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(
        Guid id, [FromServices] DownloadAttachmentHandler handler, CancellationToken cancellationToken)
    {
        var file = await handler.HandleAsync(User.GetUserId(), id, cancellationToken);

        // Browsers must neither guess another type nor open the file as a page of this site.
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType, file.FileName);
    }
}
