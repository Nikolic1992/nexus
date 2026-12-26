using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Auth;

public sealed class AuthorizationTests(NexusApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_endpoint_without_any_attribute_is_closed_to_anonymous_callers()
    {
        using var browser = new BrowserClient(factory);

        using var response = await browser.SendAsync(HttpMethod.Get, "/test/probe/no-attribute");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.unauthenticated", (await BrowserClient.ProblemAsync(response)).GetProperty("code").GetString());

        await browser.RegisterAsync();
        Assert.Equal(HttpStatusCode.NoContent, await browser.StatusOfAsync("/test/probe/no-attribute"));
    }

    /// <summary>Opening an endpoint to the public has to be a deliberate change to this list.</summary>
    [Fact]
    public void Only_these_endpoints_are_public()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(e => (Endpoint: e, Action: e.Metadata.GetMetadata<ControllerActionDescriptor>()))
            .Where(e => e.Action is not null)
            .ToList();

        var open = endpoints
            .Where(e => e.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || e.Endpoint.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(e => $"{e.Action!.ControllerName}.{e.Action.ActionName}")
            .Order();

        Assert.NotEmpty(endpoints);
        Assert.Equal(["Auth.Login", "Auth.Logout", "Auth.Refresh", "Auth.Register", "System.GetStatus"], open);
    }

    [Theory]
    [InlineData(Roles.Requester, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Agent, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Manager, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Admin, HttpStatusCode.NoContent, HttpStatusCode.Forbidden, HttpStatusCode.NoContent)]
    [InlineData(Roles.SuperAdmin, HttpStatusCode.NoContent, HttpStatusCode.NoContent, HttpStatusCode.Forbidden)]
    public async Task Access_follows_the_role(
        string role, HttpStatusCode permission, HttpStatusCode twoPermissions, HttpStatusCode roleOnly)
    {
        using var browser = new BrowserClient(factory);
        var user = await browser.RegisterAsync();
        await factory.SetRoleAsync(user.Id, role);
        await browser.LoginAsync(user.Email);

        Assert.Equal(permission, await browser.StatusOfAsync("/test/probe/permission"));
        Assert.Equal(twoPermissions, await browser.StatusOfAsync("/test/probe/two-permissions"));
        Assert.Equal(roleOnly, await browser.StatusOfAsync("/test/probe/role"));
    }

    [Fact]
    public async Task A_refusal_explains_itself()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        using var response = await browser.SendAsync(HttpMethod.Get, "/test/probe/permission");

        var problem = await BrowserClient.ProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.GetProperty("code").GetString());
        Assert.Equal("You do not have access to this", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Removing_a_role_takes_effect_before_the_access_token_expires()
    {
        using var browser = new BrowserClient(factory);
        var user = await browser.RegisterAsync();
        await factory.SetRoleAsync(user.Id, Roles.Admin);
        await browser.LoginAsync(user.Email);
        Assert.Equal(HttpStatusCode.NoContent, await browser.StatusOfAsync("/test/probe/permission"));

        await factory.SetRoleAsync(user.Id, Roles.Requester);
        await ForgetCachedAccessAsync(user.Id);

        Assert.Equal(HttpStatusCode.Forbidden, await browser.StatusOfAsync("/test/probe/permission"));
    }

    [Fact]
    public async Task A_deactivated_user_is_shut_out()
    {
        using var browser = new BrowserClient(factory);
        var user = await browser.RegisterAsync();

        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.IsActive, false), Cancellation));
        await ForgetCachedAccessAsync(user.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, await browser.StatusOfAsync("/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.RefreshAsync());
        using var login = await browser.PostAsync(
            "/api/v1/auth/login", new { email = user.Email, password = BrowserClient.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Roles_written_into_a_token_are_not_believed()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        // Signed with the real key, so only the server's habit of ignoring these claims protects us.
        browser.AccessToken = Forge(browser.AccessToken!, extra:
        [
            new Claim("role", Roles.Admin), new Claim("permission", Permissions.UsersManage),
        ]);

        Assert.Equal(HttpStatusCode.OK, await browser.StatusOfAsync("/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.Forbidden, await browser.StatusOfAsync("/test/probe/permission"));
        Assert.Equal(HttpStatusCode.Forbidden, await browser.StatusOfAsync("/test/probe/role"));
    }

    [Theory]
    [InlineData("control", HttpStatusCode.OK)]
    [InlineData("other key", HttpStatusCode.Unauthorized)]
    [InlineData("issuer", HttpStatusCode.Unauthorized)]
    [InlineData("audience", HttpStatusCode.Unauthorized)]
    [InlineData("expired", HttpStatusCode.Unauthorized)]
    [InlineData("type", HttpStatusCode.Unauthorized)]
    [InlineData("unsigned", HttpStatusCode.Unauthorized)]
    [InlineData("garbage", HttpStatusCode.Unauthorized)]
    public async Task Only_tokens_issued_by_this_api_are_accepted(string defect, HttpStatusCode expected)
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();
        var real = browser.AccessToken!;

        browser.AccessToken = defect switch
        {
            "other key" => Forge(real, key: RandomNumberGenerator.GetBytes(32)),
            "issuer" => Forge(real, issuer: "someone-else"),
            "audience" => Forge(real, audience: "another-app"),
            "expired" => Forge(real, expires: DateTime.UtcNow.AddMinutes(-1)),
            "type" => Forge(real, type: "JWT"),
            "unsigned" => Unsigned(real),
            "garbage" => "not.a.token",
            _ => Forge(real),
        };

        Assert.Equal(expected, await browser.StatusOfAsync("/api/v1/auth/me"));
    }

    private static string Forge(
        string original,
        byte[]? key = null,
        string issuer = "nexus-api",
        string audience = "nexus-web",
        string type = "at+jwt",
        DateTime? expires = null,
        IEnumerable<Claim>? extra = null)
    {
        var claims = new JsonWebToken(original).Claims.Where(c => c.Type is "sub" or "stamp").Concat(extra ?? []);

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = type,
            Issuer = issuer,
            Audience = audience,
            NotBefore = DateTime.UtcNow.AddHours(-1),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(5),
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key ?? Convert.FromBase64String(NexusApiFactory.SigningKey)),
                SecurityAlgorithms.HmacSha256),
        });
    }

    private static string Unsigned(string original)
    {
        var header = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes("""{"alg":"none","typ":"at+jwt"}"""));
        return $"{header}.{original.Split('.')[1]}.";
    }

    /// <summary>Skips the wait of up to a minute for the cached copy to expire.</summary>
    private async Task ForgetCachedAccessAsync(Guid userId) =>
        await factory.Services.GetRequiredService<HybridCache>().RemoveAsync($"perm:{userId}", Cancellation);
}
