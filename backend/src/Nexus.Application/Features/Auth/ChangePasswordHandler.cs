using Microsoft.AspNetCore.Identity;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Auth;

public sealed class ChangePasswordHandler(
    IApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    PasswordVerifier passwordVerifier,
    ISessionService sessions,
    AuditTrail audit)
{
    /// <summary>
    /// Ends every session, because a password is often changed after someone else has learnt it, and
    /// returns a new one for the browser that made the change.
    /// </summary>
    public async Task<AuthSession?> HandleAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await FindAsync(userId);

        if (!await passwordVerifier.VerifyAsync(user, request.CurrentPassword, cancellationToken))
        {
            throw new RequestValidationException("currentPassword", "This is not your current password.");
        }

        var securityStamp = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var current = await FindAsync(userId)
                    ?? throw new InvalidOperationException("The user disappeared while the password was being changed.");
                var changed = await userManager.ChangePasswordAsync(current, request.CurrentPassword, request.NewPassword);

                if (!changed.Succeeded)
                {
                    throw changed.ToValidationException("newPassword");
                }

                await sessions.RevokeAllAsync(userId, ct);
                audit.Record(
                    current.OrganizationId, userId, AuditActions.PasswordChanged,
                    new AuditSubject(AuditEntities.User, userId, current.DisplayName));
                await db.SaveChangesAsync(ct);
                return current.SecurityStamp;
            },
            cancellationToken);

        return await sessions.StartAsync(userId, securityStamp, cancellationToken);
    }

    private Task<ApplicationUser?> FindAsync(Guid userId) => userManager.FindByIdAsync(userId.ToString());
}
