namespace JobTracker.Infrastructure.Identity;

/// <summary>Refresh-token settings, bound from the <c>RefreshToken</c> configuration section.</summary>
public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    /// <summary>
    /// How long each refresh token is valid. Every refresh issues a new one, so a session stays alive while it is
    /// used at least this often, and ends after this long without activity.
    /// </summary>
    public int LifetimeDays { get; set; } = 14;

    /// <summary>
    /// After a token is rotated, presenting it again within this many seconds is treated as a concurrent request
    /// (e.g. two tabs refreshing at once) and simply fails. Later reuse means the token was copied: the whole family
    /// is revoked. 0 disables the grace period.
    /// </summary>
    public int ReuseGraceSeconds { get; set; } = 10;
}
