using Microsoft.AspNetCore.Identity;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Auth;

public sealed class LoginHandler(
    UserManager<ApplicationUser> userManager,
    PasswordVerifier passwordVerifier,
    ISessionService sessions)
{
    /// <summary>
    /// Returns null for every kind of failure. Telling an unknown address, a wrong password and a locked
    /// account apart would let anyone find out who has an account.
    /// </summary>
    public async Task<AuthSession?> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        return await passwordVerifier.VerifyAsync(user, request.Password, cancellationToken)
            ? await sessions.StartAsync(user!.Id, user.SecurityStamp, cancellationToken)
            : null;
    }
}
