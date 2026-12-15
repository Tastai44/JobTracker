using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using static JobTracker.API.IntegrationTests.Infrastructure.PostgresApiFactory;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class AuthEndpointsTests(PostgresApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<(string Email, AuthResponse Auth)> RegisterAsync()
    {
        var email = UniqueEmail();
        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest(email, TestPassword));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (email, await response.ReadAsync<AuthResponse>());
    }

    private Task<HttpResponseMessage> GetMeAsync(string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task Register_ReturnsTokenThatAuthenticatesTheUser()
    {
        var email = UniqueEmail();

        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest($"  {email} ", TestPassword));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/auth/me", response.Headers.Location!.AbsolutePath);
        var auth = await response.ReadAsync<AuthResponse>();
        Assert.Equal("Bearer", auth.TokenType);
        Assert.Equal(email, auth.User.Email);
        Assert.InRange(auth.ExpiresAtUtc, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(16)); // 15 by default

        var me = await GetMeAsync(auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(auth.User, await me.ReadAsync<UserDto>());
    }

    [Fact]
    public async Task Register_WithExistingEmail_Returns409_IgnoringCase()
    {
        var (email, _) = await RegisterAsync();

        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest(email.ToUpperInvariant(), TestPassword));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("alllowercase1")] // no uppercase
    [InlineData("NoDigitsHere")]
    [InlineData("Sh0rt")]
    public async Task Register_WithWeakPassword_Returns400OnPassword(string password)
    {
        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest(UniqueEmail(), password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadValidationProblemAsync();
        Assert.Equal(["password"], problem.Errors.Keys);
    }

    [Fact]
    public async Task Register_WithInvalidEmail_Returns400OnEmail()
    {
        var response = await _client.PostJsonAsync("/api/auth/register", new RegisterRequest("not-an-email", TestPassword));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("email", (await response.ReadValidationProblemAsync()).Errors.Keys);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsWorkingToken()
    {
        var (email, registered) = await RegisterAsync();

        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email.ToUpperInvariant(), TestPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.ReadAsync<AuthResponse>();
        Assert.Equal(registered.User, auth.User);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(auth.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownEmail_Returns401WithSameMessage()
    {
        var (email, _) = await RegisterAsync();

        var wrongPassword = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, "Wrong-Passw0rd"));
        var unknownEmail = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(UniqueEmail(), TestPassword));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal("application/problem+json", wrongPassword.Content.Headers.ContentType?.MediaType);
        Assert.Equal((await wrongPassword.ReadProblemAsync()).Detail, (await unknownEmail.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Login_AfterFiveFailures_LocksTheAccount()
    {
        var (email, _) = await RegisterAsync();

        for (var i = 0; i < 5; i++)
            await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, "Wrong-Passw0rd"));
        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, TestPassword));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_SuccessResetsFailureCount()
    {
        var (email, _) = await RegisterAsync();

        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 4; i++)
                await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, "Wrong-Passw0rd"));
            var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(email, TestPassword));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401ProblemDetails()
    {
        var response = await GetMeAsync(token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    public static TheoryData<string> RejectedTokens => new()
    {
        "not-a-jwt",
        CreateToken(signingKey: "a-different-signing-key-of-sufficient-length-0123"),
        CreateToken(expires: DateTime.UtcNow.AddMinutes(-5)),
        CreateToken(audience: "SomeOtherApi"),
        CreateToken(issuer: "SomeoneElse"),
        CreateUnsignedToken(),
        CreateToken(subject: ""),          // no "sub" claim
        CreateToken(subject: "not-a-guid"),
    };

    [Theory]
    [MemberData(nameof(RejectedTokens))]
    public async Task ProtectedEndpoints_RejectInvalidTokens(string token)
    {
        var me = await GetMeAsync(token);
        var data = new HttpRequestMessage(HttpMethod.Get, "/api/companies");
        data.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var companies = await _client.SendAsync(data);

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, companies.StatusCode);
    }

    [Fact]
    public async Task TokenForUnknownUser_IsRejectedByMe()
    {
        // Correctly signed, but for a user that doesn't exist (e.g. deleted after the token was issued).
        var response = await GetMeAsync(CreateToken());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/companies")]
    [InlineData("/api/applications")]
    public async Task DataEndpoints_WithoutToken_Return401(string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task HealthChecks_AllowAnonymousAccess()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/live")).StatusCode);
    }

    private static string CreateToken(
        string signingKey = JwtSigningKey, string issuer = JwtIssuer, string audience = JwtAudience, DateTime? expires = null,
        string? subject = null)
    {
        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = expiresAt.AddMinutes(-20),
            NotBefore = expiresAt.AddMinutes(-20),
            Expires = expiresAt,
            Subject = subject == ""
                ? new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Email, "nosub@example.com")])
                : new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, subject ?? Guid.NewGuid().ToString())]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
        });
    }

    // alg "none": must never be accepted.
    private static string CreateUnsignedToken() => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = JwtIssuer,
        Audience = JwtAudience,
        Expires = DateTime.UtcNow.AddMinutes(10),
        Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString())]),
    });
}
