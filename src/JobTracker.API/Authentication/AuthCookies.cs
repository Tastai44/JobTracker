using JobTracker.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace JobTracker.API.Authentication;

/// <summary>
/// Writes, clears and reads the refresh-token cookie. It is HttpOnly, so page scripts (including injected ones) can
/// never read the refresh token; the short-lived access token is returned in the body and kept in memory.
/// </summary>
public sealed class AuthCookies(IOptions<AuthCookieOptions> options)
{
    private AuthCookieOptions Settings => options.Value;

    public void AppendRefreshToken(HttpContext context, IssuedRefreshToken token) =>
        context.Response.Cookies.Append(Settings.Name, token.Token, Create(context, token.ExpiresAtUtc));

    /// <summary>Tells the browser to drop the cookie (same name, path and flags, expired).</summary>
    public void DeleteRefreshToken(HttpContext context) =>
        context.Response.Cookies.Delete(Settings.Name, Create(context, expiresAtUtc: null));

    public string? ReadRefreshToken(HttpRequest request) =>
        request.Cookies.TryGetValue(Settings.Name, out var token) && !string.IsNullOrWhiteSpace(token) ? token : null;

    public static bool HasCsrfHeader(HttpRequest request) =>
        !string.IsNullOrEmpty(request.Headers[AuthCookieOptions.CsrfHeaderName]);

    private CookieOptions Create(HttpContext context, DateTime? expiresAtUtc) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Path = AuthCookieOptions.Path,
        IsEssential = true,
        Secure = Settings.SecurePolicy switch
        {
            CookieSecurePolicy.Always => true,
            CookieSecurePolicy.None => false,
            _ => context.Request.IsHttps,
        },
        Expires = expiresAtUtc is { } expires
            ? new DateTimeOffset(DateTime.SpecifyKind(expires, DateTimeKind.Utc))
            : null,
    };
}
