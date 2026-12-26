using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Auth;

public sealed class GetCurrentUserHandler(IApplicationDbContext db, IUserAccessReader accessReader)
{
    public async Task<CurrentUser?> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var access = await accessReader.GetAsync(userId, cancellationToken);

        return access is null
            ? null
            : await db.Users
                .Where(u => u.Id == userId)
                .Select(u => new CurrentUser(u.Id, u.Email!, u.DisplayName, access.Roles, access.Permissions))
                .SingleOrDefaultAsync(cancellationToken);
    }
}

public sealed class UpdateProfileHandler(IApplicationDbContext db, GetCurrentUserHandler getCurrentUser)
{
    public async Task<CurrentUser?> HandleAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        user.Rename(request.DisplayName);
        await db.SaveChangesAsync(cancellationToken);
        return await getCurrentUser.HandleAsync(userId, cancellationToken);
    }
}
