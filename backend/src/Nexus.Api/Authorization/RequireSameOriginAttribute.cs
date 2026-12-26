using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Nexus.Api.Authorization;

/// <summary>
/// Rejects requests that another website made a browser send. Needed only where the refresh cookie is
/// read or set; every other endpoint ignores cookies. It backs up SameSite=Strict, which still trusts
/// sibling subdomains.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireSameOriginAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!IsSameOrigin(context.HttpContext.Request))
        {
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }

    internal static bool IsSameOrigin(HttpRequest request)
    {
        // Browsers set this themselves, scripts cannot change it, and it is unaffected by proxies.
        var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();

        if (fetchSite.Length > 0)
        {
            return fetchSite is "same-origin" or "none";
        }

        var origin = request.Headers.Origin.ToString();

        // Browsers always send one of the two headers with a POST. Without either, this is not a browser,
        // and there is no cookie that a third party could be abusing.
        return origin.Length == 0
            || (Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                && string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase));
    }
}
