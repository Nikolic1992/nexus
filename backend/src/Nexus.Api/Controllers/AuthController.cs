using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nexus.Api.Authorization;
using Nexus.Api.Contracts;
using Nexus.Api.Extensions;
using Nexus.Application.Features.Auth;
using Nexus.Application.Interfaces;

namespace Nexus.Api.Controllers;

[ApiController]
[Route(BasePath)]
[RequireSameOrigin]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(ISessionService sessions) : ControllerBase
{
    public const string RefreshCookieName = "nexus_refresh";

    private const string BasePath = "api/v1/auth";

    /// <summary>Creates a Requester account and signs it in.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiting.CredentialsPolicy)]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SessionResponse>> Register(
        RegisterRequest request, [FromServices] RegisterHandler handler, CancellationToken cancellationToken) =>
        OpenSession(await handler.HandleAsync(request, cancellationToken));

    /// <summary>Exchanges an email address and password for an access token and a refresh cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiting.CredentialsPolicy)]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<SessionResponse>> Login(
        LoginRequest request, [FromServices] LoginHandler handler, CancellationToken cancellationToken)
    {
        var session = await handler.HandleAsync(request, cancellationToken);

        return session is null
            ? Unauthorized(
                "auth.invalid_credentials",
                "Email or password is incorrect",
                "Check both and try again. After several failed attempts, sign-in is paused for a few minutes.")
            : OpenSession(session);
    }

    /// <summary>Exchanges the refresh cookie for a new access token and a new cookie.</summary>
    /// <remarks>Each cookie works once. Presenting a used one ends the session it belongs to.</remarks>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<SessionResponse>> Refresh(CancellationToken cancellationToken)
    {
        var session = Request.Cookies[RefreshCookieName] is { Length: > 0 } token
            ? await sessions.RefreshAsync(token, cancellationToken)
            : null;

        return session is null ? SessionEnded() : OpenSession(session);
    }

    /// <summary>Ends the current session. Succeeds even when there is none.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (Request.Cookies[RefreshCookieName] is { Length: > 0 } token)
        {
            await sessions.RevokeAsync(token, cancellationToken);
        }

        DeleteRefreshCookie();
        return NoContent();
    }

    /// <summary>Ends every session of the signed-in user, on all devices.</summary>
    [HttpPost("logout-everywhere")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutEverywhere(
        [FromServices] SignOutEverywhereHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(User.GetUserId(), cancellationToken);
        DeleteRefreshCookie();
        return NoContent();
    }

    /// <summary>Changes the password, ends all sessions and starts a new one for the caller.</summary>
    [HttpPost("change-password")]
    [EnableRateLimiting(RateLimiting.CredentialsPolicy)]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SessionResponse>> ChangePassword(
        ChangePasswordRequest request, [FromServices] ChangePasswordHandler handler, CancellationToken cancellationToken)
    {
        var session = await handler.HandleAsync(User.GetUserId(), request, cancellationToken);
        return session is null ? SessionEnded() : OpenSession(session);
    }

    /// <summary>Returns the signed-in user with their roles and permissions.</summary>
    [HttpGet("me")]
    [ProducesResponseType<CurrentUser>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentUser>> GetCurrentUser(
        [FromServices] GetCurrentUserHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(User.GetUserId(), cancellationToken) is { } user ? user : SessionEnded();

    /// <summary>Updates the signed-in user's own profile.</summary>
    [HttpPatch("me")]
    [ProducesResponseType<CurrentUser>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CurrentUser>> UpdateProfile(
        UpdateProfileRequest request, [FromServices] UpdateProfileHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(User.GetUserId(), request, cancellationToken) is { } user ? user : SessionEnded();

    private SessionResponse OpenSession(AuthSession session)
    {
        Response.Cookies.Append(RefreshCookieName, session.RefreshToken, RefreshCookie(session.RefreshTokenExpiresAt));
        return SessionResponse.From(session);
    }

    private ObjectResult SessionEnded()
    {
        DeleteRefreshCookie();
        return Unauthorized("auth.session_ended", "Your session has ended", "Sign in again to continue.");
    }

    private ObjectResult Unauthorized(string code, string title, string detail)
    {
        var result = Problem(detail, statusCode: StatusCodes.Status401Unauthorized, title: title);
        ((ProblemDetails)result.Value!).Extensions["code"] = code;
        return result;
    }

    private void DeleteRefreshCookie() => Response.Cookies.Delete(RefreshCookieName, RefreshCookie(expires: null));

    /// <summary>Scoped to these endpoints, so the token is not sent with, or logged by, anything else.</summary>
    private static CookieOptions RefreshCookie(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = $"/{BasePath}",
        Expires = expires,
        IsEssential = true,
    };
}
