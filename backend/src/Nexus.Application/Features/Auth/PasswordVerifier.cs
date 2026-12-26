using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Auth;

/// <summary>Checks a password and counts failures towards the account lockout.</summary>
public sealed partial class PasswordVerifier(
    UserManager<ApplicationUser> userManager,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IApplicationDbContext db,
    IOptions<IdentityOptions> identityOptions,
    TimeProvider timeProvider,
    ILogger<PasswordVerifier> logger)
{
    public async Task<bool> VerifyAsync(ApplicationUser? user, string password, CancellationToken cancellationToken)
    {
        if (user is null || user.LockoutEnd > timeProvider.GetUtcNow())
        {
            // Spends the same time as a real check, so response time does not reveal which accounts exist.
            passwordHasher.HashPassword(null!, password);
            LogRejected(logger, user?.Id, user is null ? "unknown account" : "locked");
            return false;
        }

        if (await userManager.CheckPasswordAsync(user, password))
        {
            await ResetFailuresAsync(user, cancellationToken);
            return true;
        }

        await RecordFailureAsync(user.Id);
        LogRejected(logger, user.Id, "wrong password");
        return false;
    }

    /// <summary>
    /// One atomic statement. Identity's own counter uses optimistic concurrency and drops an update when
    /// two arrive together, which lets parallel guesses go uncounted. For the same reason this ignores
    /// cancellation: disconnecting early must not erase a guess.
    /// </summary>
    private Task<int> RecordFailureAsync(Guid userId)
    {
        var lockout = identityOptions.Value.Lockout;
        var max = lockout.MaxFailedAccessAttempts;
        DateTimeOffset? lockedUntil = timeProvider.GetUtcNow() + lockout.DefaultLockoutTimeSpan;

        return db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(
            update => update
                .SetProperty(u => u.LockoutEnd, u => u.AccessFailedCount + 1 >= max ? lockedUntil : u.LockoutEnd)
                .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1 >= max ? 0 : u.AccessFailedCount + 1),
            CancellationToken.None);
    }

    private async Task ResetFailuresAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        if (user.AccessFailedCount == 0)
        {
            return;
        }

        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.AccessFailedCount, 0), cancellationToken);
    }

    // The submitted email address is not logged: people sometimes type their password into that field.
    [LoggerMessage(LogLevel.Information, "Password rejected for user {UserId}: {Reason}")]
    private static partial void LogRejected(ILogger logger, Guid? userId, string reason);
}
