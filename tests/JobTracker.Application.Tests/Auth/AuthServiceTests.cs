using JobTracker.Application.Auth;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;

namespace JobTracker.Application.Tests.Auth;

public class AuthServiceTests
{
    private static readonly UserDto Sam = new(Guid.NewGuid(), "sam@example.com");
    private const string SamPassword = "Passw0rdX";

    private readonly FakeCurrentUser _currentUser = new();
    private readonly FakeRefreshTokenService _refreshTokens = new();

    private AuthService CreateService() =>
        new(new FakeIdentityService(), new FakeTokenService(), _refreshTokens, _currentUser, new RegisterRequestValidator(),
            new LoginRequestValidator());

    [Fact]
    public async Task Register_ReturnsBearerTokenForNewUser()
    {
        var response = await CreateService().RegisterAsync(new RegisterRequest("  new@example.com ", SamPassword));

        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal("new@example.com", response.User.Email); // trimmed
        Assert.Equal($"token-for-{response.User.Id}", response.AccessToken);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsToken()
    {
        var response = await CreateService().LoginAsync(new LoginRequest(Sam.Email, SamPassword));

        Assert.Equal(Sam, response.User);
        Assert.Equal($"token-for-{Sam.Id}", response.AccessToken);
    }

    [Theory]
    [InlineData("sam@example.com", "WrongPassw0rd")]
    [InlineData("nobody@example.com", SamPassword)]
    public async Task Login_WithInvalidCredentials_ThrowsUnauthorizedWithSameMessage(string email, string password)
    {
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().LoginAsync(new LoginRequest(email, password)));

        Assert.Equal("Invalid email or password.", ex.Message);
    }

    [Fact]
    public async Task GetCurrentUser_WhenAnonymous_ThrowsUnauthorized()
    {
        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().GetCurrentUserAsync());
    }

    [Fact]
    public async Task GetCurrentUser_ReturnsSignedInUser()
    {
        _currentUser.UserId = Sam.Id;

        Assert.Equal(Sam, await CreateService().GetCurrentUserAsync());
    }

    [Fact]
    public async Task GetCurrentUser_ForDeletedUser_ThrowsUnauthorized()
    {
        _currentUser.UserId = Guid.NewGuid();

        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().GetCurrentUserAsync());
    }

    [Fact]
    public async Task Refresh_WithValidToken_ReturnsNewAccessTokenAndTheRotatedRefreshToken()
    {
        var issued = await CreateService().CreateRefreshTokenAsync(Sam.Id);

        var session = await CreateService().RefreshAsync(issued.Token);

        Assert.Equal(Sam, session.Auth.User);
        Assert.Equal($"token-for-{Sam.Id}", session.Auth.AccessToken);
        Assert.NotEqual(issued.Token, session.RefreshToken.Token);
    }

    [Fact]
    public async Task Refresh_WithUnusableToken_ThrowsUnauthorized()
    {
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().RefreshAsync("unknown"));

        Assert.Equal("Your session has expired. Please sign in again.", ex.Message);
    }

    [Fact]
    public async Task Refresh_WithSupersededToken_ThrowsTheSupersededException()
    {
        await Assert.ThrowsAsync<RefreshTokenSupersededException>(() => CreateService().RefreshAsync(SupersededToken));
    }

    [Fact]
    public async Task Refresh_ForDeletedUser_ThrowsUnauthorized()
    {
        var issued = await CreateService().CreateRefreshTokenAsync(Guid.NewGuid());

        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().RefreshAsync(issued.Token));
    }

    [Fact]
    public async Task Logout_RevokesTheTokensFamily()
    {
        var issued = await CreateService().CreateRefreshTokenAsync(Sam.Id);

        await CreateService().LogoutAsync(issued.Token);

        Assert.Equal([issued.Token], _refreshTokens.Revoked);
    }

    private sealed class FakeCurrentUser : ICurrentUser
    {
        public Guid? UserId { get; set; }
    }

    private sealed class FakeIdentityService : IIdentityService
    {
        public Task<UserDto> RegisterAsync(string email, string password, CancellationToken cancellationToken = default) =>
            Task.FromResult(new UserDto(Guid.NewGuid(), email));

        public Task<UserDto?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken = default) =>
            Task.FromResult(email == Sam.Email && password == SamPassword ? Sam : null);

        public Task<UserDto?> FindByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(userId == Sam.Id ? Sam : null);
    }

    private sealed class FakeTokenService : IAccessTokenService
    {
        public AccessToken CreateToken(UserDto user) => new($"token-for-{user.Id}", DateTime.UtcNow.AddHours(1));
    }

    private const string SupersededToken = "superseded";

    /// <summary>Tokens are valid once; the real rotation and reuse rules are covered by the integration tests.</summary>
    private sealed class FakeRefreshTokenService : IRefreshTokenService
    {
        private readonly Dictionary<string, Guid> _live = [];
        public List<string> Revoked { get; } = [];

        public Task<IssuedRefreshToken> IssueAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Issue(userId));

        public Task<RefreshTokenRotation> RotateAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult(token == SupersededToken ? RefreshTokenRotation.SupersededByConcurrentRefresh
                : _live.Remove(token, out var userId) ? RefreshTokenRotation.Success(new RotatedRefreshToken(userId, Issue(userId)))
                : RefreshTokenRotation.Rejected);

        public Task RevokeFamilyAsync(string token, CancellationToken cancellationToken = default)
        {
            Revoked.Add(token);
            return Task.CompletedTask;
        }

        private IssuedRefreshToken Issue(Guid userId)
        {
            var token = Guid.NewGuid().ToString("N");
            _live[token] = userId;
            return new IssuedRefreshToken(token, DateTime.UtcNow.AddDays(14));
        }
    }
}
