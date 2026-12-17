using JobTracker.API.Authentication;
using JobTracker.API.Infrastructure;
using JobTracker.Application.Auth;
using JobTracker.Application.Common.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobTracker.API.Controllers;

/// <remarks>
/// Register and login return a short-lived access token in the body (send it as <c>Authorization: Bearer</c>) and
/// set a long-lived refresh token in an HttpOnly cookie scoped to <c>/api/auth</c>. Browser apps keep the access token
/// in memory only and call <c>refresh</c> to get a new one (e.g. after a page reload or when it expires).
/// </remarks>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(IAuthService auth, AuthCookies cookies) : ControllerBase
{
    /// <summary>Creates an account and returns an access token for it.</summary>
    /// <remarks>
    /// Passwords need at least 8 characters, including a digit, a lowercase and an uppercase letter. Also sets the
    /// HttpOnly refresh-token cookie.
    /// </remarks>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(ProductionHosting.AuthRateLimitPolicy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var response = await auth.RegisterAsync(request, cancellationToken);
        await StartSessionAsync(response, cancellationToken);
        return CreatedAtAction(nameof(Me), null, response);
    }

    /// <summary>Exchanges an email and password for an access token.</summary>
    /// <remarks>
    /// After 5 failed attempts in a row the account is locked for 5 minutes. Also sets the HttpOnly refresh-token
    /// cookie.
    /// </remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ProductionHosting.AuthRateLimitPolicy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<AuthResponse> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var response = await auth.LoginAsync(request, cancellationToken);
        await StartSessionAsync(response, cancellationToken);
        return response;
    }

    /// <summary>Exchanges the refresh-token cookie for a new access token.</summary>
    /// <remarks>
    /// Needs the HttpOnly cookie set by register or login, and an <c>X-Requested-With</c> header (any value). Each
    /// refresh token works once: the response sets its replacement. Reusing an old one ends the session. On 401 the
    /// cookie is cleared and the user must sign in again, except when the token was replaced moments ago by a
    /// concurrent refresh (e.g. another tab): then the cookie is left alone and a retry uses its successor.
    /// </remarks>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken cancellationToken)
    {
        // Without the header the request may be forged: refuse it, but leave the cookie alone.
        var token = cookies.ReadRefreshToken(Request);
        if (token is null || !AuthCookies.HasCsrfHeader(Request))
            return SessionExpired();

        try
        {
            var session = await auth.RefreshAsync(token, cancellationToken);
            cookies.AppendRefreshToken(HttpContext, session.RefreshToken);
            return session.Auth;
        }
        catch (RefreshTokenSupersededException)
        {
            // Another request (e.g. another tab) just rotated this token and the browser most likely holds its
            // successor already. Clearing the cookie would delete that successor, so leave it; the client retries.
            return SessionExpired();
        }
        catch (UnauthorizedException)
        {
            // Handled here rather than by the exception handler, which would discard the cookie deletion.
            cookies.DeleteRefreshToken(HttpContext);
            return SessionExpired();
        }
    }

    /// <summary>Signs out: revokes the refresh token's session and clears its cookie.</summary>
    /// <remarks>
    /// Anonymous, so it works with an expired access token. Access tokens already issued stay valid until they
    /// expire (15 minutes at most by default); the client should discard its copy.
    /// </remarks>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (cookies.ReadRefreshToken(Request) is { } token)
            await auth.LogoutAsync(token, cancellationToken);
        cookies.DeleteRefreshToken(HttpContext);
        return NoContent();
    }

    /// <summary>Returns the user the access token belongs to.</summary>
    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public Task<UserDto> Me(CancellationToken cancellationToken) => auth.GetCurrentUserAsync(cancellationToken);

    private ObjectResult SessionExpired() => Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Unauthorized.",
        detail: "Your session has expired. Please sign in again.");

    private async Task StartSessionAsync(AuthResponse response, CancellationToken cancellationToken)
    {
        var refreshToken = await auth.CreateRefreshTokenAsync(response.User.Id, cancellationToken);
        cookies.AppendRefreshToken(HttpContext, refreshToken);
    }
}
