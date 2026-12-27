using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Nexus.Application.Features.Tickets;

namespace Nexus.Api.Contracts;

/// <summary>
/// Sends a file while it is being written. A failure before the first part is an ordinary error answer. A
/// later one ends the connection without completing the response, which browsers report as a failed
/// download.
/// </summary>
public sealed class StreamedFileResult(TicketExport file) : IActionResult
{
    public const string Csv = "text/csv";

    public Task ExecuteResultAsync(ActionContext context)
    {
        var response = context.HttpContext.Response;
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(file.FileName);

        response.ContentType = $"{Csv}; charset=utf-8";
        response.Headers.ContentDisposition = disposition.ToString();
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = "private, no-store";

        return file.WriteAsync(response.Body, context.HttpContext.RequestAborted);
    }
}
