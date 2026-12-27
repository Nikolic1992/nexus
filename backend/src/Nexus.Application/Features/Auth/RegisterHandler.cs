using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Auth;

/// <summary>Self-registration always creates a Requester. Only an administrator can grant another role.</summary>
public sealed class RegisterHandler(
    IApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ISessionService sessions,
    AuditTrail audit)
{
    public async Task<AuthSession> HandleAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        ApplicationUser user;

        try
        {
            user = await db.ExecuteInTransactionAsync(ct => CreateUserAsync(request, ct), cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two registrations for one address can both pass Identity's check; the unique index stops the second.
            var normalizedEmail = userManager.NormalizeEmail(request.Email.Trim());

            if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken))
            {
                throw EmailTaken();
            }

            throw;
        }

        return await sessions.StartAsync(user.Id, user.SecurityStamp, cancellationToken)
            ?? throw new InvalidOperationException("A newly registered user could not be signed in.");
    }

    private async Task<ApplicationUser> CreateUserAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        // NEXUS runs a single organisation; version 7 identifiers sort by age, so this is the seeded one.
        var organizationId = await db.Organizations
            .OrderBy(o => o.Id)
            .Select(o => (Guid?)o.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("No organisation exists. Run the API once with --seed.");

        var user = ApplicationUser.Create(organizationId, request.Email, request.DisplayName);
        var created = await userManager.CreateAsync(user, request.Password);

        if (!created.Succeeded)
        {
            throw created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                ? EmailTaken()
                : created.ToValidationException("password");
        }

        var assigned = await userManager.AddToRoleAsync(user, Roles.Requester);

        if (!assigned.Succeeded)
        {
            throw new InvalidOperationException($"The {Roles.Requester} role could not be assigned.");
        }

        audit.Record(
            organizationId, user.Id, AuditActions.UserRegistered, new AuditSubject(AuditEntities.User, user.Id, user.DisplayName),
            [new AuditChange("role", null, Roles.Requester)]);
        await db.SaveChangesAsync(cancellationToken);
        return user;
    }

    // This does reveal that the address has an account. Hiding it needs a confirmation email, and email
    // delivery is outside the first version. The rate limit keeps bulk probing slow.
    private static RequestValidationException EmailTaken() =>
        new("email", "An account with this email address already exists.");
}
