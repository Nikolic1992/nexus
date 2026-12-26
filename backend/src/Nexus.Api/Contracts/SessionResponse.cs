using Nexus.Application.Features.Auth;

namespace Nexus.Api.Contracts;

/// <summary>The refresh token is absent on purpose: it travels only in an HttpOnly cookie.</summary>
public sealed record SessionResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, CurrentUser User)
{
    public static SessionResponse From(AuthSession session) =>
        new(session.AccessToken, session.AccessTokenExpiresAt, session.User);

    public override string ToString() => nameof(SessionResponse);
}
