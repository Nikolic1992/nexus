using Microsoft.AspNetCore.Identity;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Auth;

public sealed class SignOutEverywhereHandler(
    IApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ISessionService sessions,
    IUserAccessReader accessReader)
{
    public async Task HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var user = await userManager.FindByIdAsync(userId.ToString())
                    ?? throw new InvalidOperationException("The signed-in user no longer exists.");
                var updated = await userManager.UpdateSecurityStampAsync(user);

                if (!updated.Succeeded)
                {
                    throw new InvalidOperationException("The security stamp could not be changed.");
                }

                await sessions.RevokeAllAsync(userId, ct);
                return true;
            },
            cancellationToken);

        // Replaces the cached stamp, which makes access tokens that are still in circulation stop working.
        await accessReader.GetFreshAsync(userId, cancellationToken);
    }
}
