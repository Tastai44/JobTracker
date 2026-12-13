using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Tests.Support;
using JobTracker.Domain.Common;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Tests.Services;

public class JobApplicationServiceTests : ServiceTestBase
{
    [Fact]
    public async Task Create_StartsInWishlist_WithOneHistoryEntryAndAllowedNextStatuses()
    {
        var company = await CreateCompanyAsync();

        var application = await Applications().CreateAsync(new CreateJobApplicationRequest(
            company.Id, " Backend Engineer ", Salary: new SalaryDto(100_000, 120_000, "aud")));

        Assert.Equal("Backend Engineer", application.JobTitle);
        Assert.Equal(new CompanyRefDto(company.Id, company.Name), application.Company);
        Assert.Equal(ApplicationStatus.Wishlist, application.Status);
        Assert.Equal(new SalaryDto(100_000, 120_000, "AUD"), application.Salary);
        Assert.Equal([ApplicationStatus.Applied, ApplicationStatus.Withdrawn], application.AllowedNextStatuses);
        var created = Assert.Single(application.StatusHistory);
        Assert.Null(created.FromStatus);
    }

    [Fact]
    public async Task Create_WithAppliedOn_StartsAsApplied()
    {
        var company = await CreateCompanyAsync();

        var application = await CreateApplicationAsync(company.Id, appliedOn: Today);

        Assert.Equal(ApplicationStatus.Applied, application.Status);
        Assert.Equal(Today, application.AppliedOn);
        Assert.Equal(2, application.StatusHistory.Count);
    }

    [Fact]
    public async Task Create_ForUnknownOrAnotherUsersCompany_ThrowsValidationErrorOnCompanyId()
    {
        var company = await CreateCompanyAsync();
        CurrentUserId = Guid.NewGuid();

        foreach (var companyId in new[] { Guid.NewGuid(), company.Id })
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(() =>
                Applications().CreateAsync(new CreateJobApplicationRequest(companyId, "Engineer")));
            Assert.Equal("CompanyId", Assert.Single(ex.Errors).PropertyName);
        }
    }

    [Fact]
    public async Task Update_MovesToAnotherOfTheUsersCompanies()
    {
        var first = await CreateCompanyAsync("First");
        var second = await CreateCompanyAsync("Second");
        var application = await CreateApplicationAsync(first.Id);

        var updated = await Applications().UpdateAsync(application.Id,
            new UpdateJobApplicationRequest(second.Id, "Senior Engineer", WorkMode: WorkMode.Remote, Notes: "Moved"));

        Assert.Equal(second.Id, updated.Company.Id);
        Assert.Equal("Senior Engineer", updated.JobTitle);
        Assert.Equal("Moved", updated.Notes);
        Assert.NotNull(updated.UpdatedAtUtc);
    }

    [Fact]
    public async Task ChangeStatus_RecordsHistory_AndClosesOnTerminalStatus()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(company.Id);

        await Applications().ChangeStatusAsync(application.Id, new ChangeStatusRequest(ApplicationStatus.Applied, "Online", Today));
        await Applications().ChangeStatusAsync(application.Id, new ChangeStatusRequest(ApplicationStatus.Offer));
        var accepted = await Applications().ChangeStatusAsync(application.Id, new ChangeStatusRequest(ApplicationStatus.Accepted, "Signed"));

        Assert.True(accepted.IsClosed);
        Assert.NotNull(accepted.ClosedAtUtc);
        Assert.Empty(accepted.AllowedNextStatuses);
        Assert.Equal(Today, accepted.AppliedOn);

        var history = await Applications().GetStatusHistoryAsync(application.Id);
        Assert.Equal(
            [ApplicationStatus.Wishlist, ApplicationStatus.Applied, ApplicationStatus.Offer, ApplicationStatus.Accepted],
            history.Select(h => h.ToStatus));
        Assert.Equal(["Online", "Signed"], history.Where(h => h.Note is not null).Select(h => h.Note));
    }

    [Fact]
    public async Task ChangeStatus_InvalidTransition_ThrowsConflict_AndChangesNothing()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(company.Id);

        var ex = await Assert.ThrowsAsync<BusinessConflictException>(() =>
            Applications().ChangeStatusAsync(application.Id, new ChangeStatusRequest(ApplicationStatus.Offer)));

        Assert.Contains("Allowed: Applied, Withdrawn", ex.Message);
        Assert.Single(await Applications().GetStatusHistoryAsync(application.Id));
        Assert.Equal(ApplicationStatus.Wishlist, (await Applications().GetAsync(application.Id)).Status);
    }

    [Fact]
    public async Task ClosedApplication_RejectsUpdates_ButAcceptsNotes()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(company.Id);
        await Applications().ChangeStatusAsync(application.Id, new ChangeStatusRequest(ApplicationStatus.Withdrawn));

        await Assert.ThrowsAsync<BusinessConflictException>(() =>
            Applications().UpdateAsync(application.Id, new UpdateJobApplicationRequest(company.Id, "Changed")));
        var withNotes = await Applications().UpdateNotesAsync(application.Id, new UpdateNotesRequest("Reflection"));

        Assert.Equal("Reflection", withNotes.Notes);
    }

    [Fact]
    public async Task Delete_RemovesTheApplicationWithItsChildren()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(company.Id, appliedOn: Today);
        await Interviews().ScheduleAsync(application.Id, new(InterviewType.Video, Now.UtcDateTime.AddDays(1)));
        await Notes().AddAsync(application.Id, new("A note"));

        await Applications().DeleteAsync(application.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => Applications().GetAsync(application.Id));
        using var db = NewContext();
        Assert.Empty(db.Interviews);
        Assert.Empty(db.ApplicationNotes);
        Assert.Empty(db.StatusChanges);
    }

    [Fact]
    public async Task AnotherUsersApplication_IsNotFound_ForEveryOperation()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(company.Id);
        CurrentUserId = Guid.NewGuid();
        var id = application.Id;

        await Assert.ThrowsAsync<NotFoundException>(() => Applications().GetAsync(id));
        await Assert.ThrowsAsync<NotFoundException>(() => Applications().GetStatusHistoryAsync(id));
        await Assert.ThrowsAsync<NotFoundException>(() => Applications().UpdateNotesAsync(id, new UpdateNotesRequest("x")));
        await Assert.ThrowsAsync<NotFoundException>(() => Applications().ChangeStatusAsync(id, new ChangeStatusRequest(ApplicationStatus.Applied)));
        await Assert.ThrowsAsync<NotFoundException>(() => Applications().DeleteAsync(id));
        Assert.Equal(0, (await Applications().ListAsync(new JobApplicationQuery())).TotalCount);
    }

    [Fact]
    public async Task List_CombinesFilters()
    {
        var canva = await CreateCompanyAsync("Canva");
        var atlassian = await CreateCompanyAsync("Atlassian");
        await Applications().CreateAsync(new(canva.Id, "Frontend Engineer", WorkMode: WorkMode.Remote));
        var backend = await Applications().CreateAsync(new(canva.Id, "Backend Engineer", WorkMode: WorkMode.Remote,
            EmploymentType: EmploymentType.FullTime, AppliedOn: Today.AddDays(-3)));
        var data = await Applications().CreateAsync(new(atlassian.Id, "Data Analyst", WorkMode: WorkMode.Hybrid,
            AppliedOn: Today.AddDays(-20)));
        await Applications().ChangeStatusAsync(data.Id, new ChangeStatusRequest(ApplicationStatus.Rejected));

        async Task<Guid[]> Ids(JobApplicationQuery query) =>
            (await Applications().ListAsync(query)).Items.Select(i => i.Id).ToArray();

        Assert.Equal([backend.Id], await Ids(new() { Search = "engineer", Status = [ApplicationStatus.Applied] }));
        Assert.Equal([data.Id], await Ids(new() { Search = "ATLASS" }));            // company name
        Assert.Equal([backend.Id], await Ids(new() { WorkMode = WorkMode.Remote, EmploymentType = EmploymentType.FullTime }));
        Assert.Equal([backend.Id], await Ids(new() { OpenOnly = true, AppliedFrom = Today.AddDays(-30) }));
        Assert.Equal([data.Id, backend.Id], await Ids(new() { AppliedTo = Today, Sort = JobApplicationSort.AppliedOn, Descending = false }));
        Assert.Equal(2, (await Applications().ListAsync(new() { CompanyId = canva.Id })).TotalCount);
    }

    [Fact]
    public async Task List_InvalidQuery_ThrowsValidationException()
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() => Applications().ListAsync(new JobApplicationQuery
        {
            AppliedFrom = Today, AppliedTo = Today.AddDays(-1), Status = [(ApplicationStatus)99], PageSize = 0,
        }));

        Assert.Equal(3, ex.Errors.Select(e => e.PropertyName).Distinct().Count());
    }
}
