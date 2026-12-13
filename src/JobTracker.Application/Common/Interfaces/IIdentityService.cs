using JobTracker.Application.Auth;

namespace JobTracker.Application.Common.Interfaces;

/// <summary>User accounts and password checks. Implemented with ASP.NET Core Identity in Infrastructure.</summary>
public interface IIdentityService
{
    /// <summary>
    /// Creates a user whose user name is their email. Throws a <c>ValidationException</c> when the password or email
    /// is rejected, and a <c>ConflictException</c> when the email is already registered.
    /// </summary>
    Task<UserDto> RegisterAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the user when the email and password match and the account is not locked out, otherwise null.
    /// Failed attempts count towards lockout.
    /// </summary>
    Task<UserDto?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken = default);

    Task<UserDto?> FindByIdAsync(Guid userId, CancellationToken cancellationToken = default);
}
