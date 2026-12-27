using System.Net;
using System.Text.Json;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Api;

public sealed class HttpConventionsTests(NexusApiFactory factory)
{
    private const string CorrelationHeader = "X-Correlation-ID";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_well_formed_correlation_id_is_echoed()
    {
        using var response = await SendAsync("/health/live", "client-request-42");

        Assert.Equal("client-request-42", Assert.Single(response.Headers.GetValues(CorrelationHeader)));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("forged entry [ERR] admin logged in")]
    public async Task A_malformed_correlation_id_is_replaced(string supplied)
    {
        using var response = await SendAsync("/health/live", supplied);

        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues(CorrelationHeader)));
    }

    [Fact]
    public async Task Unknown_routes_return_problem_details_carrying_the_correlation_id()
    {
        using var response = await SendAsync("/api/v1/nothing-here", "client-request-43");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("client-request-43", body.RootElement.GetProperty("traceId").GetString());
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task Api_documentation_is_not_served_outside_development(string path)
    {
        using var response = await SendAsync(path, "client-request-44");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/api/v1/system/status")]
    [InlineData("/api/v1/tickets")]
    [InlineData("/api/v1/nothing-here")]
    public async Task Every_answer_carries_the_security_headers(string path)
    {
        using var response = await SendAsync(path, "client-request-45");

        AssertSecurityHeaders(response);
    }

    /// <summary>The answer to a failure starts by clearing the headers, so there they are the first to go missing.</summary>
    [Fact]
    public async Task An_unexpected_failure_keeps_the_headers_and_says_nothing_about_its_cause()
    {
        using var browser = new BrowserClient(factory);
        await browser.RegisterAsync();

        using var response = await browser.SendAsync(HttpMethod.Get, "/test/probe/failure");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        AssertSecurityHeaders(response);
        Assert.DoesNotContain("Only the log", await response.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal(
            "default-src 'none'; frame-ancestors 'none'",
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private async Task<HttpResponseMessage> SendAsync(string path, string correlationId)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation(CorrelationHeader, correlationId);
        return await client.SendAsync(request, Cancellation);
    }
}
