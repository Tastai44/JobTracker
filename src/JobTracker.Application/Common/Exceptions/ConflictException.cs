namespace JobTracker.Application.Common.Exceptions;

/// <summary>The request conflicts with the current state, e.g. a duplicate name. Mapped to HTTP 409.</summary>
public class ConflictException(string message) : Exception(message);
