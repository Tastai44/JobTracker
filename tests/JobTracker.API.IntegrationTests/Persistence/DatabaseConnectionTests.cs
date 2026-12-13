using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.API.IntegrationTests.Persistence;

[Collection(PostgresCollection.Name)]
public class DatabaseConnectionTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Database_CanConnect()
    {
        await using var db = factory.CreateDbContext();

        Assert.True(await db.Database.CanConnectAsync());
    }

    [Fact]
    public async Task Migrations_AreAllApplied()
    {
        await using var db = factory.CreateDbContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(await db.Database.GetAppliedMigrationsAsync(), m => m.EndsWith("_InitialCreate"));
    }

    [Fact]
    public async Task Model_HasNoChangesMissingFromMigrations()
    {
        await using var db = factory.CreateDbContext();

        Assert.False(db.Database.HasPendingModelChanges(),
            "The EF Core model has changes not captured in a migration. Run 'dotnet ef migrations add <Name>'.");
    }

    [Theory]
    [InlineData("companies")]
    [InlineData("job_applications")]
    [InlineData("interviews")]
    [InlineData("status_changes")]
    [InlineData("users")]
    public async Task CoreTables_Exist(string table)
    {
        await using var db = factory.CreateDbContext();

        var exists = await db.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'public' AND table_name = {table}) AS \"Value\"")
            .SingleAsync();

        Assert.True(exists);
    }

    [Fact]
    public async Task ReadinessHealthCheck_ReportsHealthy()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
