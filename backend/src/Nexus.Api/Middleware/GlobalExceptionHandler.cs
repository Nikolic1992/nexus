using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Domain.Exceptions;

namespace Nexus.Api.Middleware;

/// <summary>
/// Turns exceptions into RFC 9457 problem details. Only messages written for users leave the server;
/// everything else becomes a generic 500 whose correlation ID leads to the log entry.
/// </summary>
public sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // Nobody is listening for a response; the status only affects the request log.
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        var problem = Describe(exception);

        if (problem.Status >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(logger, exception, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
        });
    }

    public static ProblemDetails Describe(Exception exception) => exception switch
    {
        DomainException domain => Problem(
            StatusCodes.Status422UnprocessableEntity, "Business rule violated", domain.Message, domain.Code),

        RequestValidationException validation => new ValidationProblemDetails(
            new Dictionary<string, string[]> { [validation.Field] = validation.Messages })
        {
            Status = StatusCodes.Status400BadRequest,
        },

        DbUpdateConcurrencyException => Problem(
            StatusCodes.Status409Conflict,
            "The record was changed by someone else",
            "Reload the latest version and apply your changes again.",
            "concurrency.conflict"),

        BadHttpRequestException badRequest => Problem(
            badRequest.StatusCode, "The request could not be read", null, "request.malformed"),

        _ => Problem(
            StatusCodes.Status500InternalServerError,
            "Something went wrong on our side",
            "Try again. If it keeps happening, contact support and quote the correlation ID.",
            "server.unexpected"),
    };

    private static ProblemDetails Problem(int status, string title, string? detail, string code) => new()
    {
        Status = status,
        Title = title,
        Detail = detail,
        Extensions = { ["code"] = code },
    };

    [LoggerMessage(LogLevel.Error, "Unhandled exception on {Method} {Path}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path);
}
