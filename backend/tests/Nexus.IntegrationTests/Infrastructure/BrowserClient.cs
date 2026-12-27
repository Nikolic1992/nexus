using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Nexus.Api.Contracts;
using Nexus.Application.Features.Auth;

namespace Nexus.IntegrationTests.Infrastructure;

/// <summary>
/// Sends requests as the web app does, but keeps the refresh cookie in plain sight so that a test can
/// steal it, repeat it or withhold it.
/// </summary>
internal sealed class BrowserClient(WebApplicationFactory<Program> host) : IDisposable
{
    public const string Password = "correct horse battery";
    public const string CookieName = "nexus_refresh";

    private readonly HttpClient http = Connect(host);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public string? AccessToken { get; set; }

    public string? RefreshToken { get; set; }

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@nexus.example";

    public void Dispose() => http.Dispose();

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        Action<HttpRequestMessage>? configure = null,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body as HttpContent ?? (body is null ? null : JsonContent.Create(body, options: TestJson.Options));

        if (AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        }

        if (RefreshToken is not null && path.StartsWith("/api/v1/auth", StringComparison.Ordinal))
        {
            request.Headers.Add("Cookie", $"{CookieName}={RefreshToken}");
        }

        configure?.Invoke(request);
        return await http.SendAsync(request, completion, Cancellation);
    }

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);

    public async Task<HttpStatusCode> StatusOfAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);
        return response.StatusCode;
    }

    /// <summary>Sends a request that has to succeed, and reads the answer.</summary>
    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null)
    {
        using var response = await SendAsync(method, path, body);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {response.StatusCode} {await response.Content.ReadAsStringAsync(Cancellation)}");
        var result = await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Cancellation);
        Assert.NotNull(result);
        return result;
    }

    public Task<T> GetAsync<T>(string path) => SendAsync<T>(HttpMethod.Get, path);

    /// <summary>Sends a request that has to fail with this status, and returns the problem details.</summary>
    public async Task<JsonElement> RefusedAsync(HttpStatusCode expected, HttpMethod method, string path, object? body = null)
    {
        using var response = await SendAsync(method, path, body);
        Assert.True(expected == response.StatusCode, $"{method} {path}: expected {expected}, got {response.StatusCode} {await response.Content.ReadAsStringAsync(Cancellation)}");
        return await ProblemAsync(response);
    }

    /// <summary>Registers a new Requester and keeps its tokens.</summary>
    public async Task<CurrentUser> RegisterAsync(string? email = null)
    {
        using var response = await PostAsync(
            "/api/v1/auth/register", new RegisterRequest("Test Person", email ?? NewEmail(), Password));
        return await AcceptSessionAsync(response);
    }

    public async Task<CurrentUser> LoginAsync(string email, string password = Password)
    {
        using var response = await PostAsync("/api/v1/auth/login", new LoginRequest(email, password));
        return await AcceptSessionAsync(response);
    }

    public async Task<HttpStatusCode> RefreshAsync()
    {
        using var response = await PostAsync("/api/v1/auth/refresh");

        if (response.IsSuccessStatusCode)
        {
            await AcceptSessionAsync(response);
        }

        return response.StatusCode;
    }

    public async Task<CurrentUser> AcceptSessionAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>(TestJson.Options, Cancellation);
        Assert.NotNull(session);
        AccessToken = session.AccessToken;
        RefreshToken = CookieValue(response);
        return session.User;
    }

    public static string SetCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(CookieName, StringComparison.Ordinal));

    public static async Task<JsonElement> ProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
    }

    private static HttpClient Connect(WebApplicationFactory<Program> host)
    {
        lock (NexusApiFactory.Registration)
        {
            return host.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = false,
            });
        }
    }

    private static string CookieValue(HttpResponseMessage response) => SetCookie(response).Split(';')[0].Split('=', 2)[1];
}
