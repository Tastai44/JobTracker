using Microsoft.AspNetCore.Http;

namespace JobTracker.API.Authentication;

/// <summary>
/// Settings for the HttpOnly refresh-token cookie set by register and login, bound from the <c>AuthCookie</c>
/// configuration section.
/// </summary>
public sealed class AuthCookieOptions
{
    public const string SectionName = "AuthCookie";

    /// <summary>
    /// <c>POST /api/auth/refresh</c> must send this header (any value). Browsers can't add custom headers to
    /// cross-site requests without a CORS preflight, which this API doesn't allow, so a forged cross-site request
    /// can't use the cookie even where SameSite doesn't apply (e.g. same-site subdomains).
    /// </summary>
    public const string CsrfHeaderName = "X-Requested-With";

    /// <summary>The cookie is only sent to the auth endpoints, never to the data API or static files.</summary>
    public const string Path = "/api/auth";

    public string Name { get; set; } = "jobtracker_refresh";

    /// <summary>
    /// <c>Always</c> (default) marks the cookie Secure. <c>SameAsRequest</c> (Development) marks it Secure only on
    /// https requests, so the cookie also works on http://localhost behind a dev proxy.
    /// </summary>
    public CookieSecurePolicy SecurePolicy { get; set; } = CookieSecurePolicy.Always;
}
