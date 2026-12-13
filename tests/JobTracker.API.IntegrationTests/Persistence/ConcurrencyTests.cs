using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using JobTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.API.IntegrationTests.Persistence;

/// <summary>Two requests that load the same version of an application can't both save it (optimistic concurrency).</summary>
[Collection(PostgresCollection.Name)]
public class ConcurrencyTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private Guid _ownerId;
    private Guid _applicationId;

    public async Task InitializeAsync()
    {
        _ownerId = await factory.CreateUserAsync();
        var company = Company.Create(_ownerId, "Canva");
        var application = JobApplication.Create(_ownerId, company.Id, "Engineer");
        application.MarkAsApplied(new DateOnly(2026, 11, 2));

        await using var db = CreateDbContext();
        db.Companies.Add(company);
        db.JobApplications.Add(application);
        await db.SaveChangesAsync();
        _applicationId = application.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private ApplicationDbContext CreateDbContext() => factory.CreateDbContext(_ownerId);

    private Task<JobApplication> LoadAsync(ApplicationDbContext db) =>
        db.JobApplications.Include(a => a.Interviews).SingleAsync(a => a.Id == _applicationId);

    [Fact]
    public async Task ConflictingStatusChanges_SecondSaveFails_AndHistoryHasOneTransition()
    {
        await using var first = CreateDbContext();
        await using var second = CreateDbContext();
        var a1 = await LoadAsync(first);
        var a2 = await LoadAsync(second);

        a1.ChangeStatus(ApplicationStatus.Rejected);
        a2.ChangeStatus(ApplicationStatus.Offer); // valid from the stale Applied state
        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        await using var check = CreateDbContext();
        var saved = await check.JobApplications.Include(a => a.StatusHistory).SingleAsync(a => a.Id == _applicationId);
        Assert.Equal(ApplicationStatus.Rejected, saved.Status);
        Assert.Equal([ApplicationStatus.Wishlist, ApplicationStatus.Applied, ApplicationStatus.Rejected],
            saved.StatusHistory.OrderBy(s => s.ChangedAtUtc).Select(s => s.ToStatus));
    }

    [Fact]
    public async Task ChildChange_AlsoConflicts_BecauseItTouchesTheRoot()
    {
        var at = new DateTime(2026, 11, 20, 1, 0, 0, DateTimeKind.Utc);
        await using var first = CreateDbContext();
        await using var second = CreateDbContext();
        var a1 = await LoadAsync(first);
        var a2 = await LoadAsync(second);

        // Each schedules an interview at the same time; each one alone passes the clash check.
        a1.ScheduleInterview(InterviewType.PhoneScreen, at);
        a2.ScheduleInterview(InterviewType.Video, at);
        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task SequentialSaves_FromFreshLoads_Succeed()
    {
        await using (var db = CreateDbContext())
        {
            (await LoadAsync(db)).AddNote("First");
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            (await LoadAsync(db)).ChangeStatus(ApplicationStatus.Interviewing);
            await db.SaveChangesAsync();
        }

        await using var check = CreateDbContext();
        Assert.Equal(ApplicationStatus.Interviewing,
            (await check.JobApplications.SingleAsync(a => a.Id == _applicationId)).Status);
    }
}
