using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using JobTracker.Domain.ValueObjects;
using JobTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobTracker.API.IntegrationTests.Persistence;

[Collection(PostgresCollection.Name)]
public class JobApplicationPersistenceTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private static readonly DateOnly AppliedOn = new(2026, 11, 2);
    private static readonly DateTime InterviewAt = new(2026, 11, 10, 1, 0, 0, DateTimeKind.Utc);

    // Each test runs as its own user, through a context that sees only that user's data.
    private Guid _ownerId;

    public async Task InitializeAsync() => _ownerId = await factory.CreateUserAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private ApplicationDbContext CreateDbContext() => factory.CreateDbContext(_ownerId);

    private async Task<Guid> CreateCompanyAsync(string name)
    {
        var company = Company.Create(_ownerId, name);
        await using var db = CreateDbContext();
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        return company.Id;
    }

    [Fact]
    public async Task Aggregate_RoundTripsWithChildrenAndValueObject()
    {
        var companyId = await CreateCompanyAsync("Atlassian");
        var application = JobApplication.Create(
            _ownerId, companyId, "Graduate Software Engineer",
            jobUrl: "https://example.com/jobs/1",
            location: "Sydney",
            workMode: WorkMode.Hybrid,
            employmentType: EmploymentType.Graduate,
            salary: SalaryRange.Create(90_000m, 110_000.50m, "aud"),
            notes: "Referral from a friend");
        application.MarkAsApplied(AppliedOn);
        application.ScheduleInterview(InterviewType.PhoneScreen, InterviewAt, "Zoom");

        await using (var db = CreateDbContext())
        {
            db.JobApplications.Add(application);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var loaded = await db.JobApplications
                .Include(a => a.Interviews)
                .Include(a => a.StatusHistory)
                .SingleAsync(a => a.Id == application.Id);

            Assert.Equal(companyId, loaded.CompanyId);
            Assert.Equal(WorkMode.Hybrid, loaded.WorkMode);
            Assert.Equal(EmploymentType.Graduate, loaded.EmploymentType);
            Assert.Equal(ApplicationStatus.Interviewing, loaded.Status);
            Assert.Equal(AppliedOn, loaded.AppliedOn);
            Assert.Equal(SalaryRange.Create(90_000m, 110_000.50m, "AUD"), loaded.Salary);

            var interview = Assert.Single(loaded.Interviews);
            Assert.Equal(InterviewAt, interview.ScheduledAtUtc);
            Assert.Equal(DateTimeKind.Utc, interview.ScheduledAtUtc.Kind);
            Assert.Equal(InterviewOutcome.Pending, interview.Outcome);

            Assert.Equal(
                [ApplicationStatus.Wishlist, ApplicationStatus.Applied, ApplicationStatus.Interviewing],
                loaded.StatusHistory.OrderBy(s => s.ChangedAtUtc).Select(s => s.ToStatus));
        }
    }

    [Fact]
    public async Task Aggregate_WithoutSalary_LoadsNullSalary()
    {
        var application = JobApplication.Create(_ownerId, await CreateCompanyAsync("Canva"), "Backend Engineer");

        await using (var db = CreateDbContext())
        {
            db.JobApplications.Add(application);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var loaded = await db.JobApplications.SingleAsync(a => a.Id == application.Id);
            Assert.Null(loaded.Salary);
        }
    }

    [Fact]
    public async Task AddingChildToTrackedAggregate_InsertsNewRows()
    {
        var application = JobApplication.Create(_ownerId, await CreateCompanyAsync("Canva"), "Backend Engineer");
        application.MarkAsApplied(AppliedOn);
        await using (var db = CreateDbContext())
        {
            db.JobApplications.Add(application);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var loaded = await db.JobApplications
                .Include(a => a.Interviews)
                .Include(a => a.StatusHistory)
                .SingleAsync(a => a.Id == application.Id);
            loaded.ScheduleInterview(InterviewType.Technical, InterviewAt);
            loaded.ChangeStatus(ApplicationStatus.Rejected, "Not progressing");
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var loaded = await db.JobApplications
                .Include(a => a.Interviews)
                .Include(a => a.StatusHistory)
                .SingleAsync(a => a.Id == application.Id);

            Assert.Equal(ApplicationStatus.Rejected, loaded.Status);
            Assert.NotNull(loaded.ClosedAtUtc);
            Assert.Equal(InterviewOutcome.Cancelled, Assert.Single(loaded.Interviews).Outcome);
            Assert.Equal(4, loaded.StatusHistory.Count); // Wishlist, Applied, Interviewing, Rejected
        }
    }

    [Fact]
    public async Task DeletingApplication_CascadesToChildren()
    {
        var application = JobApplication.Create(_ownerId, await CreateCompanyAsync("Atlassian"), "Engineer");
        application.MarkAsApplied(AppliedOn);
        application.ScheduleInterview(InterviewType.Video, InterviewAt);
        await using (var db = CreateDbContext())
        {
            db.JobApplications.Add(application);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            await db.JobApplications.Where(a => a.Id == application.Id).ExecuteDeleteAsync();
        }

        await using (var db = CreateDbContext())
        {
            Assert.False(await db.Interviews.AnyAsync(i => i.JobApplicationId == application.Id));
            Assert.False(await db.StatusChanges.AnyAsync(s => s.JobApplicationId == application.Id));
        }
    }

    [Theory]
    [InlineData("salary_min = 200, salary_max = 100, salary_currency = 'AUD'", "ck_job_applications_salary_min_lte_max")]
    [InlineData("salary_min = -1, salary_currency = 'AUD'", "ck_job_applications_salary_min_non_negative")]
    [InlineData("salary_min = 1, salary_currency = 'au1'", "ck_job_applications_salary_currency_iso")]
    [InlineData("status = 'Bogus'", "ck_job_applications_status")]
    [InlineData("status = 'Rejected'", "ck_job_applications_closed_at_matches_status")]
    public async Task CheckConstraints_RejectInvalidRows(string assignments, string expectedConstraint)
    {
        var application = JobApplication.Create(_ownerId, await CreateCompanyAsync("Atlassian"), "Engineer");
        await using var db = CreateDbContext();
        db.JobApplications.Add(application);
        await db.SaveChangesAsync();

        // Bypass the domain to prove the database enforces the rule on its own.
#pragma warning disable EF1002 // assignments come from test data, the id is parameterised
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync($"UPDATE job_applications SET {assignments} WHERE id = {{0}}", application.Id));
#pragma warning restore EF1002

        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        Assert.Equal(expectedConstraint, ex.ConstraintName);
    }

    [Fact]
    public async Task ForeignKey_RejectsOrphanInterview()
    {
        await using var db = CreateDbContext();

        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO interviews (id, job_application_id, type, scheduled_at_utc, outcome, created_at_utc)
            VALUES ({Guid.NewGuid()}, {Guid.NewGuid()}, 'Video', now(), 'Pending', now())
            """));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
    }

    [Fact]
    public async Task QueryFilter_HidesOtherUsersRows_IncludingFromBulkDeletes()
    {
        var application = JobApplication.Create(_ownerId, await CreateCompanyAsync("Canva"), "Engineer");
        await using (var db = CreateDbContext())
        {
            db.JobApplications.Add(application);
            await db.SaveChangesAsync();
        }

        var otherUser = await factory.CreateUserAsync();
        await using (var other = factory.CreateDbContext(otherUser))
        {
            Assert.False(await other.Companies.AnyAsync(c => c.Id == application.CompanyId));
            Assert.False(await other.JobApplications.AnyAsync(a => a.Id == application.Id));
            Assert.Equal(0, await other.JobApplications.Where(a => a.Id == application.Id).ExecuteDeleteAsync());
        }

        await using (var anonymous = factory.CreateDbContext(currentUserId: null))
        {
            Assert.False(await anonymous.JobApplications.AnyAsync(a => a.Id == application.Id));
        }

        await using (var db = CreateDbContext())
        {
            Assert.True(await db.JobApplications.AnyAsync(a => a.Id == application.Id));
        }
    }

    [Fact]
    public async Task ForeignKey_RejectsApplicationForAnotherUsersCompany()
    {
        var otherUser = await factory.CreateUserAsync();
        var otherUsersCompany = Company.Create(otherUser, "Canva");
        await using (var other = factory.CreateDbContext(otherUser))
        {
            other.Companies.Add(otherUsersCompany);
            await other.SaveChangesAsync();
        }

        // Bypass the services' checks: the composite (company_id, owner_id) key stops it in the database.
        await using var db = CreateDbContext();
        db.JobApplications.Add(JobApplication.Create(_ownerId, otherUsersCompany.Id, "Engineer"));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        var postgres = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);
        Assert.Equal("fk_job_applications_companies_company_id_owner_id", postgres.ConstraintName);
    }

    [Fact]
    public async Task DeletingUser_CascadesToTheirCompaniesAndApplications()
    {
        var application = JobApplication.Create(_ownerId, await CreateCompanyAsync("Atlassian"), "Engineer");
        application.MarkAsApplied(AppliedOn);
        await using (var db = CreateDbContext())
        {
            db.JobApplications.Add(application);
            await db.SaveChangesAsync();
            await db.Users.Where(u => u.Id == _ownerId).ExecuteDeleteAsync();
        }

        await using (var db = CreateDbContext())
        {
            Assert.False(await db.Companies.IgnoreQueryFilters().AnyAsync(c => c.OwnerId == _ownerId));
            Assert.False(await db.JobApplications.IgnoreQueryFilters().AnyAsync(a => a.OwnerId == _ownerId));
            Assert.False(await db.StatusChanges.AnyAsync(s => s.JobApplicationId == application.Id));
        }
    }
}
