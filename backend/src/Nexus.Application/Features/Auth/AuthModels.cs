namespace Nexus.Application.Features.Auth;

// Requests that carry passwords override ToString: a record would otherwise print them into any log.

public sealed record RegisterRequest(string DisplayName, string Email, string Password)
{
    public override string ToString() => nameof(RegisterRequest);
}

public sealed record LoginRequest(string Email, string Password)
{
    public override string ToString() => nameof(LoginRequest);
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword)
{
    public override string ToString() => nameof(ChangePasswordRequest);
}

public sealed record UpdateProfileRequest(string DisplayName);

public sealed record CurrentUser(
    Guid Id,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public sealed record AuthSession(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    CurrentUser User)
{
    public override string ToString() => nameof(AuthSession);
}
