using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Nexus.Application.Interfaces;
using Nexus.Infrastructure.Identity;

namespace Nexus.Api.Authorization;

internal static class JwtAuthentication
{
    public static void AddJwtAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((bearer, auth) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = auth.Value.Issuer,
                    ValidateAudience = true,
                    ValidAudience = auth.Value.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(auth.Value.SigningKeyBytes),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidTypes = [AccessTokenIssuer.TokenType],
                };
                bearer.Events = new JwtBearerEvents { OnTokenValidated = AddCurrentAccessAsync };
            });
    }

    /// <summary>
    /// The token proves who is calling. What they may do is read here, on every request, so that a
    /// deactivated account or a removed role does not keep working until the token expires.
    /// </summary>
    private static async Task AddCurrentAccessAsync(TokenValidatedContext context)
    {
        var token = context.Principal!;

        if (!Guid.TryParse(token.FindFirstValue(NexusClaims.Subject), out var userId))
        {
            context.Fail("The token has no usable subject.");
            return;
        }

        var reader = context.HttpContext.RequestServices.GetRequiredService<IUserAccessReader>();
        var stamp = token.FindFirstValue(AccessTokenIssuer.StampClaim);
        var access = await reader.GetAsync(userId, context.HttpContext.RequestAborted);

        if (access?.Stamp != stamp)
        {
            // Either the token is outdated or the cached copy is. The database decides.
            access = await reader.GetFreshAsync(userId, context.HttpContext.RequestAborted);
        }

        if (access is null || access.Stamp != stamp)
        {
            context.Fail("The account was deactivated, or its password changed, after this token was issued.");
            return;
        }

        // Rebuilt from nothing but the user's identifier and the database, so that no role or permission
        // written into a token can have an effect.
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(NexusClaims.Subject, userId.ToString()),
                .. access.Roles.Select(role => new Claim(NexusClaims.Role, role)),
                .. access.Permissions.Select(permission => new Claim(NexusClaims.Permission, permission)),
            ],
            context.Scheme.Name,
            NexusClaims.Subject,
            NexusClaims.Role));
    }
}
