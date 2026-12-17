using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;

namespace JobTracker.Application.Auth;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<UserDto> GetCurrentUserAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts a refresh-token family for a user who has just registered or signed in.</summary>
    Task<IssuedRefreshToken> CreateRefreshTokenAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges a refresh token for a new access token and a new refresh token. Throws
    /// <see cref="UnauthorizedException"/> when the token is unusable (unknown, expired, revoked or reused) or its
    /// user no longer exists.
    /// </summary>
    Task<RefreshedSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes the refresh token's family. Access tokens already issued stay valid until they expire.</summary>
    Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IIdentityService identity,
    IAccessTokenService tokens,
    IRefreshTokenService refreshTokens,
    ICurrentUser currentUser,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator) : IAuthService
{
    // The same message for an unknown email, a wrong password and a locked-out account, so responses don't reveal
    // which emails are registered.
    private const string InvalidCredentials = "Invalid email or password.";

    // One message for every unusable refresh token, so responses don't reveal why (e.g. that reuse was detected).
    private const string SessionExpired = "Your session has expired. Please sign in again.";

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        await registerValidator.ValidateAndThrowAsync(request, cancellationToken);
        var user = await identity.RegisterAsync(request.Email.Trim(), request.Password, cancellationToken);
        return Issue(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        await loginValidator.ValidateAndThrowAsync(request, cancellationToken);
        var user = await identity.ValidateCredentialsAsync(request.Email.Trim(), request.Password, cancellationToken)
            ?? throw new UnauthorizedException(InvalidCredentials);
        return Issue(user);
    }

    public async Task<UserDto> GetCurrentUserAsync(CancellationToken cancellationToken = default) =>
        await identity.FindByIdAsync(currentUser.RequiredUserId(), cancellationToken)
        // A valid token for a user that no longer exists.
        ?? throw new UnauthorizedException("The user for this token no longer exists.");

    public Task<IssuedRefreshToken> CreateRefreshTokenAsync(Guid userId, CancellationToken cancellationToken = default) =>
        refreshTokens.IssueAsync(userId, cancellationToken);

    public async Task<RefreshedSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var rotation = await refreshTokens.RotateAsync(refreshToken, cancellationToken);
        if (rotation.Superseded)
            throw new RefreshTokenSupersededException(SessionExpired);
        var rotated = rotation.Rotated ?? throw new UnauthorizedException(SessionExpired);
        var user = await identity.FindByIdAsync(rotated.UserId, cancellationToken)
            ?? throw new UnauthorizedException(SessionExpired);
        return new RefreshedSession(Issue(user), rotated.Next);
    }

    public Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        refreshTokens.RevokeFamilyAsync(refreshToken, cancellationToken);

    private AuthResponse Issue(UserDto user)
    {
        var token = tokens.CreateToken(user);
        return new AuthResponse(token.Token, "Bearer", token.ExpiresAtUtc, user);
    }
}
