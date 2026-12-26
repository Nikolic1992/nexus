using Microsoft.AspNetCore.Identity;
using Nexus.Application.Common;

namespace Nexus.Application.Features.Auth;

internal static class IdentityResultExtensions
{
    public static RequestValidationException ToValidationException(this IdentityResult result, string field) =>
        new(field, [.. result.Errors.Select(e => e.Description)]);
}
