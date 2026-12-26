using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Nexus.Api.Authorization;

public static class NexusClaims
{
    public const string Subject = JwtRegisteredClaimNames.Sub;

    // Added on the server while the request is authenticated; neither is ever read from the token.
    public const string Role = "role";
    public const string Permission = "permission";

    /// <summary>Only for endpoints that require a signed-in user.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) => Guid.Parse(
        principal.FindFirstValue(Subject) ?? throw new InvalidOperationException("The request is not authenticated."));
}
