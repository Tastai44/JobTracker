namespace JobTracker.Application.Common.Exceptions;

/// <summary>The caller is not authenticated, or their credentials were rejected. Mapped to HTTP 401.</summary>
public class UnauthorizedException(string message) : Exception(message);
