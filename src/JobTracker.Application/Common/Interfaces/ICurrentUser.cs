using JobTracker.Application.Common.Exceptions;

namespace JobTracker.Application.Common.Interfaces;

/// <summary>The user making the current request. Implemented by the API from the authenticated principal.</summary>
public interface ICurrentUser
{
    /// <summary>The authenticated user's id, or null when the request is anonymous.</summary>
    Guid? UserId { get; }
}

public static class CurrentUserExtensions
{
    /// <summary>The authenticated user's id. Throws <see cref="UnauthorizedException"/> for an anonymous request.</summary>
    public static Guid RequiredUserId(this ICurrentUser currentUser) =>
        currentUser.UserId ?? throw new UnauthorizedException("Authentication is required.");
}
