using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Auth;

public sealed class SessionTests(NexusApiFactory factory)
{
    private const string Refresh = "/api/v1/auth/refresh";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_refresh_replaces_the_token()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();
        var first = browser.RefreshToken;

        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
        Assert.NotEqual(first, browser.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
    }

    [Fact]
    public async Task Replaying_a_used_token_ends_the_session_for_thief_and_owner_alike()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = factory.WithClock(clock);
        using var owner = new BrowserClient(host);
        await owner.RegisterAsync();
        using var thief = new BrowserClient(host) { RefreshToken = owner.RefreshToken };

        Assert.Equal(HttpStatusCode.OK, await owner.RefreshAsync());
        clock.Advance(TimeSpan.FromSeconds(11));

        Assert.Equal(HttpStatusCode.Unauthorized, await thief.RefreshAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await owner.RefreshAsync());
    }

    [Fact]
    public async Task Replay_ends_only_the_session_it_belongs_to()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = factory.WithClock(clock);
        using var laptop = new BrowserClient(host);
        using var phone = new BrowserClient(host);
        var user = await laptop.RegisterAsync();
        await phone.LoginAsync(user.Email);
        using var thief = new BrowserClient(host) { RefreshToken = laptop.RefreshToken };

        await laptop.RefreshAsync();
        clock.Advance(TimeSpan.FromMinutes(1));
        await thief.RefreshAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, await laptop.RefreshAsync());
        Assert.Equal(HttpStatusCode.OK, await phone.RefreshAsync());
    }

    [Fact]
    public async Task A_browser_that_lost_the_response_can_repeat_its_refresh()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        // Reloading the page aborts the request after the server has already replaced the token.
        using (await browser.PostAsync(Refresh))
        {
        }

        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
    }

    [Fact]
    public async Task A_thief_who_strikes_inside_the_grace_period_is_still_detected()
    {
        using var owner = new BrowserClient(factory);
        await owner.RegisterAsync();
        using var thief = new BrowserClient(factory) { RefreshToken = owner.RefreshToken };

        Assert.Equal(HttpStatusCode.OK, await owner.RefreshAsync());
        Assert.Equal(HttpStatusCode.OK, await thief.RefreshAsync());

        // The thief's refresh retired the owner's token, so the owner's next one exposes the theft.
        Assert.Equal(HttpStatusCode.Unauthorized, await owner.RefreshAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await thief.RefreshAsync());
    }

    [Fact]
    public async Task The_grace_period_ends_as_soon_as_the_replacement_is_used()
    {
        using var owner = new BrowserClient(factory);
        await owner.RegisterAsync();
        using var thief = new BrowserClient(factory) { RefreshToken = owner.RefreshToken };

        await owner.RefreshAsync();
        await owner.RefreshAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, await thief.RefreshAsync());
    }

    [Fact]
    public async Task Parallel_refreshes_leave_exactly_one_usable_token()
    {
        using var browser = new BrowserClient(factory);
        var user = await browser.RegisterAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => browser.PostAsync(Refresh)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await factory.WithDbAsync(db => db.RefreshTokens
            .CountAsync(t => t.UserId == user.Id && t.UsedAt == null && t.RevokedAt == null, Cancellation)));
    }

    [Fact]
    public async Task A_session_ends_after_a_week_without_use()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = factory.WithClock(clock);
        using var browser = new BrowserClient(host);
        await browser.RegisterAsync();

        clock.Advance(TimeSpan.FromDays(6.9));
        Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
        clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.RefreshAsync());
    }

    [Fact]
    public async Task A_session_ends_after_thirty_days_however_often_it_is_used()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = factory.WithClock(clock);
        using var browser = new BrowserClient(host);
        await browser.RegisterAsync();

        for (var day = 5; day < 30; day += 5)
        {
            clock.Advance(TimeSpan.FromDays(5));
            Assert.Equal(HttpStatusCode.OK, await browser.RefreshAsync());
        }

        clock.Advance(TimeSpan.FromDays(5));
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.RefreshAsync());
    }

    [Fact]
    public async Task Signing_out_revokes_the_token_and_deletes_the_cookie()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        using var response = await browser.PostAsync("/api/v1/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", BrowserClient.SetCookie(response), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.RefreshAsync());
    }

    [Fact]
    public async Task Signing_out_everywhere_stops_every_device_at_once()
    {
        using var laptop = new BrowserClient(factory);
        using var phone = new BrowserClient(factory);
        var user = await laptop.RegisterAsync();
        await phone.LoginAsync(user.Email);

        using var response = await laptop.PostAsync("/api/v1/auth/logout-everywhere");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await phone.StatusOfAsync("/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.Unauthorized, await phone.RefreshAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await laptop.RefreshAsync());
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "cross-site", HttpStatusCode.Forbidden)]
    [InlineData("Sec-Fetch-Site", "same-site", HttpStatusCode.Forbidden)]
    [InlineData("Sec-Fetch-Site", "same-origin", HttpStatusCode.OK)]
    [InlineData("Origin", "https://evil.example", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "null", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "https://localhost", HttpStatusCode.OK)]
    public async Task Another_website_cannot_use_the_cookie(string header, string value, HttpStatusCode expected)
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        using var response = await browser.SendAsync(
            HttpMethod.Post, Refresh, configure: r => r.Headers.TryAddWithoutValidation(header, value));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Refreshing_without_a_cookie_or_with_an_invented_one_is_refused()
    {
        using var browser = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.RefreshAsync());

        browser.RefreshToken = "invented";
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.RefreshAsync());
    }

    [Fact]
    public async Task Expired_tokens_are_cleaned_up_at_the_next_sign_in()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = factory.WithClock(clock);
        using var browser = new BrowserClient(host);
        var user = await browser.RegisterAsync();
        await browser.RefreshAsync();

        clock.Advance(TimeSpan.FromDays(31));
        await browser.LoginAsync(user.Email);

        Assert.Equal(1, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == user.Id, Cancellation)));
    }
}
