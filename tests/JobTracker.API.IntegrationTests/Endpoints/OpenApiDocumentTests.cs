using System.Net;
using System.Text.Json;
using JobTracker.API.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class OpenApiDocumentTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Document_IsAnonymous_AndMarksOnlyProtectedOperationsAsNeedingTheBearerToken()
    {
        // The document is only served in Development.
        using var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")).CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        var scheme = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());

        var paths = root.GetProperty("paths");
        Assert.True(HasSecurity(paths.GetProperty("/api/companies").GetProperty("get")));
        Assert.True(HasSecurity(paths.GetProperty("/api/auth/me").GetProperty("get")));
        Assert.False(HasSecurity(paths.GetProperty("/api/auth/login").GetProperty("post")));
        Assert.False(HasSecurity(paths.GetProperty("/api/auth/register").GetProperty("post")));
        Assert.False(HasSecurity(paths.GetProperty("/api/auth/refresh").GetProperty("post")));
        Assert.False(HasSecurity(paths.GetProperty("/api/auth/logout").GetProperty("post")));
    }

    private static bool HasSecurity(JsonElement operation) =>
        operation.TryGetProperty("security", out var security) && security.GetArrayLength() > 0;
}
