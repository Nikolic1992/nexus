namespace Nexus.Api.Middleware;

/// <summary>
/// The API answers with data and files, never with pages. A browser that is made to open an answer as a page
/// may run nothing in it, and no copy of what somebody was allowed to see stays behind.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
{
    public Task InvokeAsync(HttpContext context)
    {
        // The description of the API is a page with scripts, and exists only in development.
        var isPage = environment.IsDevelopment() && context.Request.Path.StartsWithSegments("/swagger");

        // Added at the last moment, because an answer to a failure starts by clearing the headers.
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";

            if (!isPage)
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                headers.TryAdd("Cache-Control", "no-store");
            }

            return Task.CompletedTask;
        });

        return next(context);
    }
}
