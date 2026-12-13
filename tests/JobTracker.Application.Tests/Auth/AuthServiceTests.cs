using JobTracker.Application.Auth;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;

namespace JobTracker.Application.Tests.Auth;

public class AuthServiceTests
{
    private static readonly UserDto Sam = new(Guid.NewGuid(), "sam@example.com");
    private const string SamPassword = "Passw0rdX";

    private readonly FakeCurrentUser _currentUser = new();

    private AuthService CreateService() =>
        new(new FakeIdentityService(), new FakeTokenService(), _currentUser, new RegisterRequestValidator(), new LoginRequestValidator());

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
}
