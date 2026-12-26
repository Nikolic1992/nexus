using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Nexus.Api.Authorization;

/// <summary>
/// Requires a permission from <see cref="Nexus.Application.Identity.Permissions"/>. The attribute carries
/// its own requirement, so no policy has to be registered under a matching name.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(string permission) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public string Permission { get; } = permission;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() =>
        [new ClaimsAuthorizationRequirement(NexusClaims.Permission, [Permission])];
}
