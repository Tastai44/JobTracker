using System.Security.Cryptography;
using System.Text;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobTracker.Infrastructure.Identity;

/// <summary>
/// Refresh tokens with rotation and reuse detection, stored as SHA-256 hashes in PostgreSQL.
/// </summary>
internal sealed class RefreshTokenService(
    ApplicationDbContext db,
    TimeProvider clock,
    IOptions<RefreshTokenOptions> options,
    ILogger<RefreshTokenService> logger) : IRefreshTokenService
{
    /// <summary>32 random bytes, base64url-encoded: 43 characters.</summary>
    private const int TokenBytes = 32;
    private const int MaxTokenLength = 64;

    private RefreshTokenOptions Settings => options.Value;

    public async Task<IssuedRefreshToken> IssueAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        // Keep the table bounded: a user's long-expired tokens serve no purpose (reuse detection needs only live ones).
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.ExpiresAtUtc < now.AddDays(-1))
            .ExecuteDeleteAsync(cancellationToken);

        var (row, token) = NewToken(userId, familyId: Guid.NewGuid(), now);
        db.RefreshTokens.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        return token;
    }

    public async Task<RefreshTokenRotation> RotateAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!LooksValid(token))
            return RefreshTokenRotation.Rejected;

        var hash = Hash(token);
        var current = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (current is null)
            return RefreshTokenRotation.Rejected;

        var now = clock.GetUtcNow().UtcDateTime;

        if (current.RevokedAtUtc is { } revokedAt)
        {
            var rotated = current.ReplacedByTokenId is not null;
            var withinGrace = now - revokedAt <= TimeSpan.FromSeconds(Settings.ReuseGraceSeconds);
            if (rotated && withinGrace)
                return RefreshTokenRotation.SupersededByConcurrentRefresh;
            if (rotated)
            {
                // A token that was already exchanged is being used again: someone holds a copy. End the session.
                logger.LogWarning("Refresh token reuse detected for user {UserId}; revoking token family {FamilyId}.",
                    current.UserId, current.FamilyId);
                await RevokeFamilyAsync(current.FamilyId, now, cancellationToken);
            }
            return RefreshTokenRotation.Rejected;
        }

        if (current.ExpiresAtUtc <= now)
            return RefreshTokenRotation.Rejected;

        var (next, issued) = NewToken(current.UserId, current.FamilyId, now);

        // Insert the successor and retire the current token in one transaction. The conditional update makes the
        // retirement atomic: of two concurrent refreshes with the same token, exactly one wins.
        var strategy = db.Database.CreateExecutionStrategy();
        var won = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.RefreshTokens.Add(next);
            await db.SaveChangesAsync(cancellationToken);

            var retired = await db.RefreshTokens
                .Where(t => t.Id == current.Id && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.RevokedAtUtc, now)
                    .SetProperty(t => t.ReplacedByTokenId, next.Id), cancellationToken);

            if (retired == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
            await transaction.CommitAsync(cancellationToken);
            return true;
        });

        // The loser of a race lost to a concurrent refresh with the same token, which is not misuse.
        return won
            ? RefreshTokenRotation.Success(new RotatedRefreshToken(current.UserId, issued))
            : RefreshTokenRotation.SupersededByConcurrentRefresh;
    }

    public async Task RevokeFamilyAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!LooksValid(token))
            return;

        var hash = Hash(token);
        var familyId = await db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);
        if (familyId is { } family)
            await RevokeFamilyAsync(family, clock.GetUtcNow().UtcDateTime, cancellationToken);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken cancellationToken) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), cancellationToken);

    private (RefreshToken Row, IssuedRefreshToken Token) NewToken(Guid userId, Guid familyId, DateTime now)
    {
        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));
        var expires = now.AddDays(Settings.LifetimeDays);
        var row = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(token),
            CreatedAtUtc = now,
            ExpiresAtUtc = expires,
        };
        return (row, new IssuedRefreshToken(token, expires));
    }

    /// <summary>Rejects obviously malformed input before it reaches the database.</summary>
    private static bool LooksValid(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length <= MaxTokenLength;

    internal static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
