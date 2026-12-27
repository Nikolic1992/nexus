using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Application.Identity;

namespace Nexus.IntegrationTests.Infrastructure;

/// <summary>
/// Exists only in the test host. Phase 2 ships the permission mechanism before the first endpoint that
/// needs one, and this lets the tests exercise it over HTTP.
/// </summary>
[ApiController]
[Route("test/probe")]
public sealed class ProbeController : ControllerBase
{
    [HttpGet("no-attribute")]
    public IActionResult NoAttribute() => NoContent();

    [HttpGet("permission")]
    [HasPermission(Permissions.UsersManage)]
    public IActionResult Permission() => NoContent();

    [HttpGet("two-permissions")]
    [HasPermission(Permissions.UsersManage)]
    [HasPermission(Permissions.SettingsManage)]
    public IActionResult TwoPermissions() => NoContent();

    [HttpGet("role")]
    [Authorize(Roles = Roles.Admin)]
    public IActionResult Role() => NoContent();

    [HttpGet("failure")]
    public IActionResult Failure() =>
        throw new InvalidOperationException($"Only the log may know this: {HttpContext.Request.Path}");
}
