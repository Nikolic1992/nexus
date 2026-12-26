using Nexus.Application.Features.Auth;

namespace Nexus.Application.Interfaces;

/// <summary>Issues, rotates and revokes the tokens behind a signed-in browser (ADR 0004).</summary>
public interface ISessionService
{
    /// <summary>
    /// Opens a session for a user whose password has just been verified. Returns null when the account
    /// was locked, deactivated or given a new password since then.
    /// </summary>
    Task<AuthSession?> StartAsync(Guid userId, string? securityStamp, CancellationToken cancellationToken);

    /// <summary>Exchanges a refresh token for a new pair. Returns null when the session is over.</summary>
    Task<AuthSession?> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Ends the session the token belongs to. Unknown tokens are ignored.</summary>
    Task RevokeAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Ends every session of a user. Joins the caller's transaction.</summary>
    Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken);
}
