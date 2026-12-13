using FluentValidation;
using FluentValidation.Results;
using JobTracker.Application.Auth;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace JobTracker.Infrastructure.Identity;

internal sealed class IdentityService(UserManager<ApplicationUser> userManager, IPasswordHasher<ApplicationUser> passwordHasher)
    : IIdentityService
{
    // Hashed once, then verified against when the email is unknown, so a login for an unknown email takes about as
    // long as one with a wrong password and response times don't reveal which emails are registered.
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), Guid.NewGuid().ToString()));

    public async Task<UserDto> RegisterAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
            throw ToException(result.Errors, email);

        return ToDto(user);
    }

    public async Task<UserDto?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            passwordHasher.VerifyHashedPassword(new ApplicationUser(), DummyPasswordHash.Value, password);
            return null;
        }

        if (await userManager.IsLockedOutAsync(user))
            return null;

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            await userManager.AccessFailedAsync(user); // Locks the account after too many failures in a row.
            return null;
        }

        if (await userManager.GetAccessFailedCountAsync(user) > 0)
            await userManager.ResetAccessFailedCountAsync(user);
        return ToDto(user);
    }

    public async Task<UserDto?> FindByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null ? null : ToDto(user);
    }

    private static UserDto ToDto(ApplicationUser user) => new(user.Id, user.Email!);

    private static Exception ToException(IEnumerable<IdentityError> errors, string email)
    {
        var list = errors.ToList();
        if (list.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
            return new ConflictException($"An account with the email '{email}' already exists.");

        // Report Identity's errors like FluentValidation's, keyed by the request field they belong to.
        return new ValidationException(list.Select(e => new ValidationFailure(
            e.Code.StartsWith("Password", StringComparison.Ordinal) ? nameof(RegisterRequest.Password) : nameof(RegisterRequest.Email),
            e.Description)));
    }
}
