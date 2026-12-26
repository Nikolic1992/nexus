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

    private async Task<HttpResponseMessage> SendAsync(string path, string correlationId)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation(CorrelationHeader, correlationId);
        return await client.SendAsync(request, Cancellation);
    }
}
