using System.Net;
using System.Text.Json;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using static JobTracker.API.IntegrationTests.Infrastructure.PostgresApiFactory;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>
/// The API as configured for production behind the reverse proxy (see deploy/docker-compose.prod.yml): forwarded
/// headers, HSTS, public API docs and the rate limit on sign-in.
/// </summary>
[Collection(PostgresCollection.Name)]
public class ProductionHostingTests(PostgresApiFactory factory)
{
    private WebApplicationFactory<Program> Production(int authRequestsPerMinute = 0) => factory.WithWebHostBuilder(b => b
        .UseEnvironment("Production")
        .UseSetting("ReverseProxy:Enabled", "true")
        .UseSetting("OpenApi:Enabled", "true")
        .UseSetting("RateLimiting:AuthRequestsPerMinute", authRequestsPerMinute.ToString()));

    private static HttpRequestMessage ViaProxy(HttpMethod method, string url, string clientIp = "203.0.113.10", object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Host = "api.example.com";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", clientIp);
        if (body is not null)
            request.Content = JsonContent(body);
        return request;
    }

    private static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body, ApiJson.Options), System.Text.Encoding.UTF8, "application/json");

    [Fact]
    public async Task HttpsViaProxy_GetsHsts_AndIsNotRedirected()
    {
        using var client = Production().CreateClient(new() { AllowAutoRedirect = false });

        var response = await client.SendAsync(ViaProxy(HttpMethod.Get, "/health/live"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Strict-Transport-Security", out var hsts));
        Assert.StartsWith("max-age=", Assert.Single(hsts));
    }

    [Fact]
    public async Task ForwardedHeaders_AreIgnoredUnlessTheProxyIsEnabled()
    {
        using var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Production"))
            .CreateClient(new() { AllowAutoRedirect = false });

        var response = await client.SendAsync(ViaProxy(HttpMethod.Get, "/health/live"));

        Assert.False(response.Headers.Contains("Strict-Transport-Security")); // still treated as plain http
    }

    [Fact]
    public async Task ApiDocs_ArePublic_WhenEnabled()
    {
        using var client = Production().CreateClient(new() { AllowAutoRedirect = false });

        var root = await client.SendAsync(ViaProxy(HttpMethod.Get, "/"));
        var document = await client.SendAsync(ViaProxy(HttpMethod.Get, "/openapi/v1.json"));
        var swagger = await client.SendAsync(ViaProxy(HttpMethod.Get, "/swagger/index.html"));

        Assert.Equal(HttpStatusCode.Redirect, root.StatusCode);
        Assert.Equal("/swagger", root.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
    }

    [Fact]
    public async Task ApiDocs_AreOff_OutsideDevelopmentByDefault()
    {
        // "Testing" environment, OpenApi:Enabled not set. Authenticated, because anonymous requests to any unmapped
        // route get 401 from the fallback policy; with a token they get 404.
        using var client = await factory.CreateAuthenticatedClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/swagger/index.html")).StatusCode);
    }

    [Fact]
    public async Task SignIn_IsRateLimitedPerClientIp()
    {
        using var client = Production(authRequestsPerMinute: 3).CreateClient();
        var login = new LoginRequest(UniqueEmail(), "WrongPassw0rd");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
            statuses.Add((await client.SendAsync(ViaProxy(HttpMethod.Post, "/api/auth/login", "198.51.100.7", login))).StatusCode);
        var limited = await client.SendAsync(ViaProxy(HttpMethod.Post, "/api/auth/login", "198.51.100.7", login));
        var otherClient = await client.SendAsync(ViaProxy(HttpMethod.Post, "/api/auth/login", "198.51.100.8", login));

        Assert.Equal(
            [HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests],
            statuses);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(int.Parse(Assert.Single(limited.Headers.GetValues("Retry-After"))) > 0);
        Assert.Equal(HttpStatusCode.Unauthorized, otherClient.StatusCode);
    }

    [Fact]
    public async Task RateLimit_DoesNotApplyToOtherEndpoints()
    {
        using var client = Production(authRequestsPerMinute: 1).CreateClient();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(ViaProxy(HttpMethod.Get, "/health/live"))).StatusCode);
    }
}
