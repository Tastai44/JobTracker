using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>
/// Goes through every endpoint the app maps and calls it without a token. Only the endpoints listed in
/// <see cref="Anonymous"/> may answer; everything else must return 401. A new endpoint is covered automatically, and
/// one made anonymous by mistake fails this test.
/// </summary>
[Collection(PostgresCollection.Name)]
public class AuthorizationCoverageTests(PostgresApiFactory factory)
{
    private static readonly HashSet<string> Anonymous =
    [
        "POST /api/auth/register",
        "POST /api/auth/login",
        "POST /api/auth/refresh",
        "POST /api/auth/logout",
        "GET /health/live",
        "GET /health/ready",
    ];

    private IReadOnlyList<(string Method, string Route)> AllEndpoints()
    {
        _ = factory.Services; // make sure the host is built
        var sources = factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>();
        return sources
            .SelectMany(s => s.Endpoints)
            .OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => (method, "/" + e.RoutePattern.RawText!.TrimStart('/'))))
            .Distinct()
            .OrderBy(e => e.Item2).ThenBy(e => e.method)
            .ToList();
    }

    /// <summary>Replaces route parameters such as <c>{id:guid}</c> with a random id.</summary>
    private static string ToUrl(string route) =>
        System.Text.RegularExpressions.Regex.Replace(route, @"\{[^}]+\}", _ => Guid.NewGuid().ToString());

    [Fact]
    public void TheAppMapsTheExpectedNumberOfEndpoints()
    {
        // Guards the test below against silently checking nothing (e.g. if endpoint discovery changes).
        Assert.True(AllEndpoints().Count >= 30, $"Only {AllEndpoints().Count} endpoints found.");
    }

    [Fact]
    public async Task EveryEndpoint_ExceptTheAnonymousOnes_Returns401WithoutAToken()
    {
        using var client = factory.CreateClient();
        var failures = new List<string>();

        foreach (var (method, route) in AllEndpoints().Where(e => !Anonymous.Contains($"{e.Method} {e.Route}")))
        {
            var request = new HttpRequestMessage(new HttpMethod(method), ToUrl(route));
            if (method is "POST" or "PUT")
                request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

            var response = await client.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
                failures.Add($"{method} {route} returned {(int)response.StatusCode}");
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void AnonymousEndpoints_AreExactlyTheAllowedOnes()
    {
        var sources = factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>();
        var anonymous = sources
            .SelectMany(s => s.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => $"{method} /{e.RoutePattern.RawText!.TrimStart('/')}"))
            .ToHashSet();

        Assert.Equal(Anonymous.Order(), anonymous.Order());
    }
}
