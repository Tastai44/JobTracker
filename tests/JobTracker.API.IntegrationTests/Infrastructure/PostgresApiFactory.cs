using JobTracker.Infrastructure;
using JobTracker.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace JobTracker.API.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the API against a throwaway PostgreSQL container and applies the real EF Core migrations.
/// Requires Docker to be running.
/// </summary>
public sealed class PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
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
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _ = Services; // Build the host now so migrations run before any test.
    }

    public ApplicationDbContext CreateDbContext() =>
        Services.CreateScope().ServiceProvider.GetRequiredService<ApplicationDbContext>();

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresApiFactory>
{
    public const string Name = "PostgreSQL";
}
