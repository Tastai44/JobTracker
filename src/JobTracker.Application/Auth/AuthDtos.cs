namespace JobTracker.Application.Auth;

public sealed record UserDto(Guid Id, string Email);

public sealed record RegisterRequest(string Email, string Password);

public sealed record LoginRequest(string Email, string Password);

/// <summary>Returned by register and login. Send the token as <c>Authorization: Bearer {accessToken}</c>.</summary>
public sealed record AuthResponse(string AccessToken, string TokenType, DateTime ExpiresAtUtc, UserDto User);

/// <summary>A new access token, plus the refresh token that replaced the one presented.</summary>
public sealed record RefreshedSession(AuthResponse Auth, Common.Interfaces.IssuedRefreshToken RefreshToken);
