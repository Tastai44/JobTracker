using FluentValidation;

namespace JobTracker.Application.Auth;

public static class AuthRules
{
    public const int EmailMaxLength = 256;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;
}

/// <summary>
/// Shape checks only. Password strength (digits, mixed case) is enforced by ASP.NET Core Identity,
/// whose errors are reported under the same <c>password</c> key.
/// </summary>
public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(AuthRules.EmailMaxLength).EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MinimumLength(AuthRules.PasswordMinLength).MaximumLength(AuthRules.PasswordMaxLength);
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(AuthRules.EmailMaxLength);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(AuthRules.PasswordMaxLength);
    }
}
