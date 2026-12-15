namespace JobTracker.Application.Common.Interfaces;

/// <summary>A refresh token as handed to the client. Only a hash of <see cref="Token"/> is stored.</summary>
public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAtUtc);

/// <summary>The result of a successful rotation: whose token it was, and the token that replaces it.</summary>
public sealed record RotatedRefreshToken(Guid UserId, IssuedRefreshToken Next);

/// <summary>The outcome of <see cref="IRefreshTokenService.RotateAsync"/>.</summary>
public sealed record RefreshTokenRotation
{
    /// <summary>The successor, when the rotation succeeded.</summary>
    public RotatedRefreshToken? Rotated { get; private init; }

    /// <summary>
    /// The token was replaced moments ago by a concurrent request (e.g. another tab). The client most likely already
    /// holds the successor, so it should retry rather than treat the session as over.
    /// </summary>
    public bool Superseded { get; private init; }

    public static RefreshTokenRotation Success(RotatedRefreshToken rotated) => new() { Rotated = rotated };
    public static readonly RefreshTokenRotation Rejected = new();
    public static readonly RefreshTokenRotation SupersededByConcurrentRefresh = new() { Superseded = true };
}

/// <summary>
/// Long-lived, single-use refresh tokens that let a browser get new short-lived access tokens without the user
/// signing in again. Tokens are grouped in families (one per sign-in): each refresh retires the presented token and
/// issues its successor. Implemented with PostgreSQL in Infrastructure.
/// </summary>
public interface IRefreshTokenService
{
    /// <summary>Starts a new family for a sign-in.</summary>
    Task<IssuedRefreshToken> IssueAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retires <paramref name="token"/> and issues its successor. Rejects tokens that are unknown, expired or revoked.
    /// A token rotated within the last few seconds (a concurrent refresh) is reported as superseded. One rotated
    /// earlier than that was copied, so its whole family is revoked.
    /// </summary>
    Task<RefreshTokenRotation> RotateAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>Revokes the token's whole family (sign-out). Unknown tokens are ignored.</summary>
    Task RevokeFamilyAsync(string token, CancellationToken cancellationToken = default);
}
