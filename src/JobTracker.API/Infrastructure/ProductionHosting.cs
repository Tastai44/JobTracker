using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace JobTracker.API.Infrastructure;

/// <summary>Settings for running behind a reverse proxy on the public internet.</summary>
public static class ProductionHosting
{
    public const string AuthRateLimitPolicy = "auth";

    /// <summary>
    /// When <c>ReverseProxy:Enabled</c> is true, the client IP and scheme are taken from the proxy's
    /// <c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c> headers, so HTTPS redirection, HSTS and rate limiting see the
    /// real client and https. Only enable this when the API can be reached through the proxy alone (as in the
    /// production Docker Compose file, where the API publishes no port): any caller could otherwise forge these headers.
    /// </summary>
    public static IServiceCollection AddReverseProxySupport(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("ReverseProxy:Enabled"))
            return services;

        return services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // The proxy's container address isn't fixed; trust is limited by the network instead (see above).
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
            options.ForwardLimit = 1;
        });
    }

    /// <summary>
    /// Limits register and login to <c>RateLimiting:AuthRequestsPerMinute</c> requests per client IP (default 10;
    /// 0 turns the limit off). Over the limit the API returns 429 problem details with a <c>Retry-After</c> header.
    /// This complements account lockout, which protects one account but not the server from many accounts.
    /// </summary>
    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var permitsPerMinute = configuration.GetValue("RateLimiting:AuthRequestsPerMinute", 10);

        return services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthRateLimitPolicy, context => permitsPerMinute <= 0
                ? RateLimitPartition.GetNoLimiter("disabled")
                : RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

                var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests.",
                        Detail = "Too many sign-in attempts from this address. Try again later.",
                    },
                });
            };
        });
    }
}
