using System.Net;
using System.Net.Http.Json;
using Nexus.Application.Features.Auth;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Auth;

public sealed class AccountTests(NexusApiFactory factory)
{
    private const string ChangePassword = "/api/v1/auth/change-password";
    private const string NewPassword = "an entirely new phrase";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Changing_the_password_keeps_this_browser_and_ends_every_other_session()
    {
        using var laptop = new BrowserClient(factory);
        using var stolen = new BrowserClient(factory);
        var user = await laptop.RegisterAsync();
        await stolen.LoginAsync(user.Email);
        Assert.Equal(HttpStatusCode.OK, await stolen.StatusOfAsync("/api/v1/auth/me"));

        using var response = await laptop.PostAsync(ChangePassword, new ChangePasswordRequest(BrowserClient.Password, NewPassword));
        await laptop.AcceptSessionAsync(response);

        Assert.Equal(HttpStatusCode.OK, await laptop.StatusOfAsync("/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.OK, await laptop.RefreshAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await stolen.StatusOfAsync("/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.Unauthorized, await stolen.RefreshAsync());

        using var oldPassword = await stolen.PostAsync("/api/v1/auth/login", new LoginRequest(user.Email, BrowserClient.Password));
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        await stolen.LoginAsync(user.Email, NewPassword);
    }

    [Fact]
    public async Task The_current_password_is_required_and_guessing_it_locks_the_account()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        for (var i = 0; i < 5; i++)
        {
            using var wrong = await browser.PostAsync(ChangePassword, new ChangePasswordRequest("not my password", NewPassword));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
            Assert.True((await BrowserClient.ProblemAsync(wrong)).GetProperty("errors").TryGetProperty("currentPassword", out _));
        }

        using var right = await browser.PostAsync(ChangePassword, new ChangePasswordRequest(BrowserClient.Password, NewPassword));
        Assert.Equal(HttpStatusCode.BadRequest, right.StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData(BrowserClient.Password)]
    [InlineData("aaaaaaaaaaaaaaaa")]
    public async Task Weak_or_unchanged_passwords_are_refused(string candidate)
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        using var response = await browser.PostAsync(ChangePassword, new ChangePasswordRequest(BrowserClient.Password, candidate));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await BrowserClient.ProblemAsync(response)).GetProperty("errors").TryGetProperty("newPassword", out _));
        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
    }

    [Fact]
    public async Task A_user_can_change_their_own_name_and_nothing_else()
    {
        using var browser = new BrowserClient(factory);
        var before = await browser.RegisterAsync();

        using var response = await browser.SendAsync(HttpMethod.Patch, "/api/v1/auth/me", new
        {
            displayName = "  Ana Marković ",
            email = "someone.else@nexus.example",
            role = "Admin",
            isActive = false,
        });
        var after = await response.Content.ReadFromJsonAsync<CurrentUser>(TestJson.Options, Cancellation);

        Assert.NotNull(after);
        Assert.Equal("Ana Marković", after.DisplayName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal(before.Roles, after.Roles);
        Assert.Equal(HttpStatusCode.OK, await browser.StatusOfAsync("/api/v1/auth/me"));
    }
}
