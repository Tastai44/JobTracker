using System.Net;
using System.Net.Http.Headers;
using JobTracker.Application.Auth;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Infrastructure;
using JobTracker.Infrastructure.Identity;
using JobTracker.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace JobTracker.API.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the API against a throwaway PostgreSQL container and applies the real EF Core migrations.
/// Requires Docker to be running.
/// </summary>
public sealed class PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestPassword = "Passw0rd-Tests";
    public const string JwtIssuer = "JobTracker";
    public const string JwtAudience = "JobTracker.API";
    public const string JwtSigningKey = "integration-tests-signing-key-0123456789-abcdef";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:17-alpine")
        .WithDatabase("jobtracker_tests")
        .Build();

    public string ConnectionString => _postgres.GetConnectionString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{DependencyInjection.ConnectionStringName}", ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Jwt:Issuer", JwtIssuer);
        builder.UseSetting("Jwt:Audience", JwtAudience);
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", "0"); // tests register many users from one address
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _ = Services; // Build the host now so migrations run before any test.
    }

    public static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    /// <summary>Registers a new user through the API and returns a client that sends their access token.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = CreateClient();
        var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(UniqueEmail(), TestPassword));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.ReadAsync<AuthResponse>();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    /// <summary>Creates a user directly with Identity, for tests that work below the HTTP layer.</summary>
    public async Task<Guid> CreateUserAsync()
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = UniqueEmail();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email };
        var result = await users.CreateAsync(user, TestPassword);
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Description)));
        return user.Id;
    }

    /// <summary>
    /// A context that sees the data of <paramref name="currentUserId"/> only, as a request by that user would.
    /// Without a user it sees no companies or applications (raw SQL and Identity tables are unaffected).
    /// </summary>
    public ApplicationDbContext CreateDbContext(Guid? currentUserId = null)
    {
        var options = Services.CreateScope().ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>();
        return new ApplicationDbContext(options, new FixedCurrentUser(currentUserId));
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private sealed record FixedCurrentUser(Guid? UserId) : ICurrentUser;
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresApiFactory>
{
    public const string Name = "PostgreSQL";
}
