namespace JobTracker.Application.Common.Exceptions;

/// <summary>
/// The refresh token was replaced moments ago by a concurrent refresh, so the client most likely already holds its
/// successor. Still a 401, but the session isn't over: the client should retry with its current cookie.
/// </summary>
public sealed class RefreshTokenSupersededException(string message) : UnauthorizedException(message);
