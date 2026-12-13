using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;

namespace JobTracker.Application.Auth;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<UserDto> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IIdentityService identity,
    IAccessTokenService tokens,
    ICurrentUser currentUser,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator) : IAuthService
{
    // The same message for an unknown email, a wrong password and a locked-out account, so responses don't reveal
    // which emails are registered.
    private const string InvalidCredentials = "Invalid email or password.";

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

    private AuthResponse Issue(UserDto user)
    {
        var token = tokens.CreateToken(user);
        return new AuthResponse(token.Token, "Bearer", token.ExpiresAtUtc, user);
    }
}
