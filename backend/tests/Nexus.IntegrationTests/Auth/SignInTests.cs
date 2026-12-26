using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Nexus.Application.Features.Auth;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Auth;

public sealed class SignInTests(NexusApiFactory factory)
{
    private const string Login = "/api/v1/auth/login";
    private const string Register = "/api/v1/auth/register";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Registering_creates_a_requester_who_is_signed_in()
    {
        using var browser = new BrowserClient(factory);
        var email = BrowserClient.NewEmail();

        var user = await browser.RegisterAsync(email);

        Assert.Equal(email, user.Email);
        Assert.Equal(["Requester"], user.Roles);
        Assert.Equal(["tickets.create", "tickets.read", "tickets.reopen"], user.Permissions);
        Assert.Equal(HttpStatusCode.OK, await browser.StatusOfAsync("/api/v1/auth/me"));
    }

    [Fact]
    public async Task A_client_cannot_choose_its_own_role()
    {
        using var browser = new BrowserClient(factory);

        using var response = await browser.PostAsync(Register, new
        {
            displayName = "Mallory",
            email = BrowserClient.NewEmail(),
            password = BrowserClient.Password,
            role = "SuperAdmin",
        });

        Assert.Equal(["Requester"], (await browser.AcceptSessionAsync(response)).Roles);
    }

    [Fact]
    public async Task The_refresh_token_travels_only_in_a_protected_cookie()
    {
        using var browser = new BrowserClient(factory);

        using var response = await browser.PostAsync(
            Register, new RegisterRequest("Cookie Test", BrowserClient.NewEmail(), BrowserClient.Password));
        await browser.AcceptSessionAsync(response);
        var cookie = BrowserClient.SetCookie(response);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(browser.RefreshToken!, body, StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Neither_the_password_nor_the_refresh_token_is_stored()
    {
        using var browser = new BrowserClient(factory);
        var user = await browser.RegisterAsync();

        var hash = await factory.WithDbAsync(db =>
            db.Users.Where(u => u.Id == user.Id).Select(u => u.PasswordHash).SingleAsync(Cancellation));
        var token = await factory.WithDbAsync(db => db.RefreshTokens.SingleAsync(t => t.UserId == user.Id, Cancellation));

        Assert.DoesNotContain(BrowserClient.Password, hash, StringComparison.Ordinal);
        Assert.Equal(32, token.TokenHash.Length);
        Assert.NotEqual(System.Text.Encoding.UTF8.GetBytes(browser.RefreshToken!), token.TokenHash);
    }

    [Fact]
    public async Task Email_addresses_are_compared_without_case_or_surrounding_space()
    {
        using var browser = new BrowserClient(factory);
        var email = BrowserClient.NewEmail();
        var registered = await browser.RegisterAsync(email);

        var user = await browser.LoginAsync($" {email.ToUpperInvariant()} ");

        Assert.Equal(registered.Id, user.Id);
    }

    [Fact]
    public async Task Unknown_address_wrong_password_and_locked_account_look_the_same()
    {
        using var browser = new BrowserClient(factory);
        var locked = BrowserClient.NewEmail();
        var known = BrowserClient.NewEmail();
        await browser.RegisterAsync(locked);
        await browser.RegisterAsync(known);
        await FailAsync(browser, locked, times: 5);

        var answers = new HashSet<string>();
        foreach (var (email, password) in new[]
        {
            (BrowserClient.NewEmail(), "wrong password"), (known, "wrong password"), (locked, BrowserClient.Password),
        })
        {
            using var response = await browser.PostAsync(Login, new LoginRequest(email, password));
            var problem = await BrowserClient.ProblemAsync(response);
            answers.Add($"{response.StatusCode} {problem.GetProperty("code")} {problem.GetProperty("title")} {problem.GetProperty("detail")}");
        }

        Assert.StartsWith("Unauthorized auth.invalid_credentials", Assert.Single(answers), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Five_failures_lock_the_account_for_five_minutes()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = factory.WithClock(clock);
        using var browser = new BrowserClient(host);
        var email = BrowserClient.NewEmail();
        await browser.RegisterAsync(email);

        await FailAsync(browser, email, times: 5);
        using var whileLocked = await browser.PostAsync(Login, new LoginRequest(email, BrowserClient.Password));
        clock.Advance(TimeSpan.FromMinutes(5));
        using var afterwards = await browser.PostAsync(Login, new LoginRequest(email, BrowserClient.Password));

        Assert.Equal(HttpStatusCode.Unauthorized, whileLocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, afterwards.StatusCode);
    }

    [Fact]
    public async Task Parallel_guesses_are_all_counted()
    {
        using var browser = new BrowserClient(factory);
        var email = BrowserClient.NewEmail();
        var user = await browser.RegisterAsync(email);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => FailAsync(browser, email, times: 1)));

        Assert.Equal(4, await factory.WithDbAsync(db =>
            db.Users.Where(u => u.Id == user.Id).Select(u => u.AccessFailedCount).SingleAsync(Cancellation)));
    }

    [Fact]
    public async Task Signing_in_clears_earlier_failures()
    {
        using var browser = new BrowserClient(factory);
        var email = BrowserClient.NewEmail();
        await browser.RegisterAsync(email);

        await FailAsync(browser, email, times: 4);
        await browser.LoginAsync(email);
        await FailAsync(browser, email, times: 4);

        await browser.LoginAsync(email);
    }

    [Fact]
    public async Task Parallel_registrations_for_one_address_create_one_account()
    {
        using var browser = new BrowserClient(factory);
        var email = BrowserClient.NewEmail();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            browser.PostAsync(Register, new RegisterRequest("Twin", email, BrowserClient.Password))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var rejected in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            var problem = await BrowserClient.ProblemAsync(rejected);
            Assert.True(problem.GetProperty("errors").TryGetProperty("email", out _));
        }
    }

    [Fact]
    public async Task Invalid_fields_are_reported_under_the_names_the_client_sent()
    {
        using var browser = new BrowserClient(factory);

        using var response = await browser.PostAsync(Register, new { email = "not-an-address", password = "short" });
        var errors = (await BrowserClient.ProblemAsync(response)).GetProperty("errors");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["displayName", "email", "password"], errors.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Enter your name.", errors.GetProperty("displayName")[0].GetString());
    }

    [Fact]
    public async Task Too_many_attempts_from_one_address_are_refused_with_a_wait_time()
    {
        await using var strict = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:CredentialAttemptsPerMinute", "2"));
        using var browser = new BrowserClient(strict);
        await FailAsync(browser, BrowserClient.NewEmail(), times: 2);

        using var response = await browser.PostAsync(Login, new LoginRequest(BrowserClient.NewEmail(), "whatever"));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        Assert.Equal("request.rate_limited", (await BrowserClient.ProblemAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Signing_in_and_calling_the_api_work_without_redis()
    {
        await using var offline = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1"));
        using var browser = new BrowserClient(offline);

        await browser.RegisterAsync();

        Assert.Equal(HttpStatusCode.OK, await browser.StatusOfAsync("/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
    }

    private static async Task FailAsync(BrowserClient browser, string email, int times)
    {
        for (var i = 0; i < times; i++)
        {
            using var response = await browser.PostAsync(Login, new LoginRequest(email, "wrong password"));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
