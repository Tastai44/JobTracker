using System.Net;
using System.Net.Http.Headers;
using JobTracker.API.Authentication;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using static JobTracker.API.IntegrationTests.Infrastructure.PostgresApiFactory;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>
/// The refresh-token cookie set by register and login, and the refresh and logout endpoints. Cookies are read from
/// Set-Cookie and sent by hand (no cookie container), so the tests see exactly which attributes the API sets.
/// </summary>
[Collection(PostgresCollection.Name)]
public class RefreshTokenEndpointsTests(PostgresApiFactory factory)
{
    private const string CookieName = "jobtracker_refresh";

    private readonly HttpClient _client = CreateClient(factory);

    private static HttpClient CreateClient(WebApplicationFactory<Program> app) => app.CreateClient(
        new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });

    private static string? SetCookieHeader(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(h => h.StartsWith($"{CookieName}=", StringComparison.Ordinal))
            : null;

    /// <summary>The cookie's value, from a Set-Cookie header such as <c>name=value; path=/api/auth; httponly</c>.</summary>
    private static string CookieValue(HttpResponseMessage response) =>
        Assert.IsType<string>(SetCookieHeader(response)).Split(';')[0][(CookieName.Length + 1)..];

    private async Task<(string Email, AuthResponse Auth, string RefreshToken)> RegisterAsync()
    {
        var email = UniqueEmail();
        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest(email, TestPassword));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (email, await response.ReadAsync<AuthResponse>(), CookieValue(response));
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string? refreshToken, bool csrfHeader = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        if (refreshToken is not null)
            request.Headers.Add("Cookie", $"{CookieName}={refreshToken}");
        if (csrfHeader)
            request.Headers.Add(AuthCookieOptions.CsrfHeaderName, "XMLHttpRequest");
        return client.SendAsync(request);
    }

    private Task<HttpResponseMessage> RefreshAsync(string? refreshToken, bool csrfHeader = true) =>
        RefreshAsync(_client, refreshToken, csrfHeader);

    private Task<HttpResponseMessage> GetMeAsync(string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task Register_SetsHttpOnlyStrictSecureRefreshCookie_ScopedToAuthEndpoints()
    {
        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest(UniqueEmail(), TestPassword));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var header = Assert.IsType<string>(SetCookieHeader(response)).ToLowerInvariant();
        Assert.Contains("httponly", header);
        Assert.Contains("samesite=strict", header);
        Assert.Contains("secure", header);
        Assert.Contains("path=/api/auth", header);
        var expires = DateTimeOffset.Parse(header.Split("expires=")[1].Split(';')[0]);
        Assert.InRange(expires, DateTimeOffset.UtcNow.AddDays(13), DateTimeOffset.UtcNow.AddDays(15));

        // The refresh token is only in the cookie; the body carries the access token as before.
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(CookieValue(response), body);
        Assert.False(string.IsNullOrEmpty((await response.ReadAsync<AuthResponse>()).AccessToken));
    }

    [Fact]
    public async Task Login_SetsANewRefreshCookie()
    {
        var (email, _, registerToken) = await RegisterAsync();

        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, TestPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(registerToken, CookieValue(response));
    }

    [Fact]
    public async Task FailedLogin_SetsNoCookie()
    {
        var (email, _, _) = await RegisterAsync();

        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, "Wrong-Passw0rd"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(SetCookieHeader(response));
    }

    [Fact]
    public async Task Refresh_ReturnsAWorkingAccessToken_AndRotatesTheCookie()
    {
        var (_, registered, refreshToken) = await RegisterAsync();

        var response = await RefreshAsync(refreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.ReadAsync<AuthResponse>();
        Assert.Equal(registered.User, auth.User);
        Assert.Equal("Bearer", auth.TokenType);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(auth.AccessToken)).StatusCode);

        var rotated = CookieValue(response);
        Assert.NotEqual(refreshToken, rotated);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(rotated)).StatusCode);
    }

    [Fact]
    public async Task Refresh_WithoutCsrfHeader_Returns401_AndKeepsTheCookie()
    {
        var (_, _, refreshToken) = await RegisterAsync();

        var response = await RefreshAsync(refreshToken, csrfHeader: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(SetCookieHeader(response)); // a forged request mustn't be able to sign the user out
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(refreshToken)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-real-token")]
    public async Task Refresh_WithoutAValidCookie_Returns401ProblemDetails(string? refreshToken)
    {
        var response = await RefreshAsync(refreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Your session has expired. Please sign in again.", (await response.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Refresh_WithRejectedToken_ClearsTheCookie()
    {
        var response = await RefreshAsync("not-a-real-token");

        var header = Assert.IsType<string>(SetCookieHeader(response)).ToLowerInvariant();
        Assert.StartsWith($"{CookieName}=;", header);
        Assert.Contains("expires=thu, 01 jan 1970", header);
        Assert.Contains("path=/api/auth", header);
    }

    [Fact]
    public async Task ReusingARotatedToken_WithinTheGracePeriod_FailsButKeepsTheSession()
    {
        var (_, _, original) = await RegisterAsync();
        var rotated = CookieValue(await RefreshAsync(original));

        // e.g. a second tab that refreshed with the same cookie at the same moment
        var reuse = await RefreshAsync(original);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Null(SetCookieHeader(reuse)); // clearing it would delete the successor the browser now holds

        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(rotated)).StatusCode);
    }

    [Fact]
    public async Task ReusingARotatedToken_AfterTheGracePeriod_RevokesTheWholeSession()
    {
        await using var app = factory.WithWebHostBuilder(b => b.UseSetting("RefreshToken:ReuseGraceSeconds", "0"));
        using var client = CreateClient(app);
        var register = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(UniqueEmail(), TestPassword));
        var original = CookieValue(register);
        var rotated = CookieValue(await RefreshAsync(client, original));
        await Task.Delay(50);

        // The old token turning up again means someone else has a copy of it.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, original)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, rotated)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentRefreshesWithTheSameToken_ExactlyOneSucceeds()
    {
        var (_, _, refreshToken) = await RegisterAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RefreshAsync(refreshToken)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r =>
        {
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            Assert.Null(SetCookieHeader(r));
        });
    }

    [Fact]
    public async Task Refresh_WithExpiredToken_Returns401()
    {
        var (_, _, refreshToken) = await RegisterAsync();
        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE refresh_tokens SET expires_at_utc = now() - interval '1 minute' WHERE token_hash = {Hash(refreshToken)}");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(refreshToken)).StatusCode);
    }

    [Fact]
    public async Task RefreshTokens_AreStoredHashed()
    {
        var (_, registered, refreshToken) = await RegisterAsync();

        await using var db = factory.CreateDbContext();
        var hashes = await db.Database
            .SqlQuery<string>($"SELECT token_hash AS \"Value\" FROM refresh_tokens WHERE user_id = {registered.User.Id}")
            .ToListAsync();

        Assert.Equal([Hash(refreshToken)], hashes);
    }

    [Fact]
    public async Task Logout_RevokesTheSession_AndClearsTheCookie()
    {
        var (_, _, original) = await RegisterAsync();
        var current = CookieValue(await RefreshAsync(original));

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Cookie", $"{CookieName}={current}");
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.StartsWith($"{CookieName}=;", SetCookieHeader(response));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(current)).StatusCode);
    }

    [Fact]
    public async Task Logout_WithoutACookie_Returns204()
    {
        var response = await _client.PostAsync("/api/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SameAsRequestPolicy_OmitsSecureOnHttp_ForLocalDevelopment()
    {
        await using var app = factory.WithWebHostBuilder(b => b.UseSetting("AuthCookie:SecurePolicy", "SameAsRequest"));
        using var client = CreateClient(app);

        var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(UniqueEmail(), TestPassword));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var header = Assert.IsType<string>(SetCookieHeader(response)).ToLowerInvariant();
        Assert.DoesNotContain("secure", header);
        Assert.Contains("httponly", header);
    }

    private static string Hash(string token) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
}
