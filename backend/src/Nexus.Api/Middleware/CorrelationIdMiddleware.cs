using System.Diagnostics;
using System.Text.RegularExpressions;
using Serilog.Context;

namespace Nexus.Api.Middleware;

/// <summary>
/// Gives each request one identifier that appears in its logs, its response header and any error body.
/// A caller's own identifier is honoured when it is well formed; anything else is replaced, which keeps
/// attacker-controlled text out of the logs.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var supplied = context.Request.Headers[HeaderName].ToString();

        var correlationId = WellFormed().IsMatch(supplied)
            ? supplied
            : Activity.Current?.TraceId.ToString() ?? Guid.CreateVersion7().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{8,64}\z")]
    private static partial Regex WellFormed();
}
