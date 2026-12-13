using System.Data.Common;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Common.Models;
using JobTracker.Domain.Enums;
using JobTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.API.IntegrationTests.Persistence;

/// <summary>
/// Checks that the indexes added for queries match the SQL EF Core generates, and that PostgreSQL can use them.
/// Test tables are tiny, so the planner would pick sequential scans anyway; turning those off (and sorts, where the
/// index should provide the order) shows whether a matching index exists.
/// </summary>
[Collection(PostgresCollection.Name)]
public class QueryPlanTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private Guid _ownerId;

    public async Task InitializeAsync() => _ownerId = await factory.CreateUserAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<string> ExplainAsync(ApplicationDbContext db, string sql, bool disableSort = false, bool disableHashAggregate = false)
    {
        await db.Database.OpenConnectionAsync();
        var connection = db.Database.GetDbConnection();
        await ExecuteAsync(connection, "SET enable_seqscan = off;"
            + (disableSort ? " SET enable_sort = off;" : "")
            + (disableHashAggregate ? " SET enable_hashagg = off;" : ""));

        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN " + sql;
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<string>();
        while (await reader.ReadAsync())
            lines.Add(reader.GetString(0));
        return string.Join('\n', lines);
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task JobTitleSearch_UsesTrigramIndex()
    {
        await using var db = factory.CreateDbContext(_ownerId);
        var pattern = SearchPattern.Contains("engineer");
        var generated = db.JobApplications
            .Where(a => EF.Functions.Like(a.JobTitle.ToUpper(), pattern, SearchPattern.Escape))
            .ToQueryString();
        Assert.Contains("upper(j.job_title) LIKE", generated);

        var plan = await ExplainAsync(db, "SELECT id FROM job_applications WHERE upper(job_title) LIKE '%ENGINEER%'");

        Assert.Contains("ix_job_applications_job_title_trgm", plan);
    }

    [Fact]
    public async Task CompanyNameSearch_UsesTrigramIndex()
    {
        await using var db = factory.CreateDbContext(_ownerId);

        var plan = await ExplainAsync(db, "SELECT id FROM companies WHERE normalized_name LIKE '%CANVA%'");

        Assert.Contains("ix_companies_normalized_name_trgm", plan);
    }

    [Fact]
    public async Task RecentSort_IsServedInOrderByTheLastActivityIndex()
    {
        await using var db = factory.CreateDbContext(_ownerId);
        var generated = db.JobApplications
            .OrderByDescending(a => a.UpdatedAtUtc ?? a.CreatedAtUtc).ThenByDescending(a => a.Id)
            .Take(20)
            .ToQueryString();
        Assert.Contains("COALESCE(j.updated_at_utc, j.created_at_utc) DESC, j.id DESC", generated);

        var plan = await ExplainAsync(db,
            $"SELECT id FROM job_applications WHERE owner_id = '{_ownerId}' " +
            "ORDER BY COALESCE(updated_at_utc, created_at_utc) DESC, id DESC LIMIT 20",
            disableSort: true);

        Assert.Contains("ix_job_applications_owner_last_activity", plan);
        Assert.DoesNotContain("Sort", plan);
    }

    [Fact]
    public async Task StatusCounts_UseOwnerStatusIndex()
    {
        await using var db = factory.CreateDbContext(_ownerId);
        var generated = db.JobApplications.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToQueryString();
        Assert.Contains("owner_id", generated);

        var plan = await ExplainAsync(db,
            $"SELECT status, count(*) FROM job_applications WHERE owner_id = '{_ownerId}' GROUP BY status",
            disableSort: true, disableHashAggregate: true); // grouping must then read status in order, from the index

        Assert.Contains("ix_job_applications_owner_id_status", plan);
    }

    [Fact]
    public async Task AppliedOnRange_UsesOwnerAppliedOnIndex()
    {
        await using var db = factory.CreateDbContext(_ownerId);

        var plan = await ExplainAsync(db,
            $"SELECT id FROM job_applications WHERE owner_id = '{_ownerId}' AND applied_on >= DATE '2026-11-01' AND applied_on <= DATE '2026-11-30' ORDER BY applied_on",
            disableSort: true); // the range and its order, from one index

        Assert.Contains("ix_job_applications_owner_id_applied_on", plan);
    }

    [Fact]
    public async Task UpcomingInterviews_UsePendingScheduleIndex()
    {
        await using var db = factory.CreateDbContext(_ownerId);
        var now = DateTime.UtcNow;
        var generated = db.Interviews
            .Where(i => i.Outcome == InterviewOutcome.Pending && i.ScheduledAtUtc >= now)
            .ToQueryString();
        Assert.Contains("i.outcome = 'Pending'", generated);

        var plan = await ExplainAsync(db,
            "SELECT id FROM interviews WHERE outcome = 'Pending' AND scheduled_at_utc >= now() ORDER BY scheduled_at_utc LIMIT 20",
            disableSort: true);

        Assert.Contains("ix_interviews_pending_scheduled_at_utc", plan);
    }
}
