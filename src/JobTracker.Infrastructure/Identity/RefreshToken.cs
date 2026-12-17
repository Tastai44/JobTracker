namespace JobTracker.Infrastructure.Identity;

/// <summary>
/// One refresh token. The raw token is only ever held by the client (in an HttpOnly cookie); this row stores its
/// SHA-256 hash, so a database leak doesn't hand out usable sessions.
/// </summary>
internal sealed class RefreshToken
{
    /// <summary>Length of <see cref="TokenHash"/>: SHA-256 as upper-case hex.</summary>
    public const int HashLength = 64;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; init; }

    /// <summary>All tokens descended from one sign-in. Revoking the family ends that session everywhere.</summary>
    public Guid FamilyId { get; init; }

    public string TokenHash { get; init; } = null!;
    public DateTime CreatedAtUtc { get; init; }
    public DateTime ExpiresAtUtc { get; init; }

    /// <summary>Set when the token is rotated, its family is revoked, or its user signs out.</summary>
    public DateTime? RevokedAtUtc { get; set; }

    /// <summary>The token issued in exchange for this one; null if it was revoked without a successor.</summary>
    public Guid? ReplacedByTokenId { get; set; }
}
