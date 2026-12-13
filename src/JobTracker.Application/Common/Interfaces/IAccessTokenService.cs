using JobTracker.Application.Auth;

namespace JobTracker.Application.Common.Interfaces;

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

/// <summary>Issues signed access tokens (JWTs) for authenticated users.</summary>
public interface IAccessTokenService
{
    AccessToken CreateToken(UserDto user);
}
