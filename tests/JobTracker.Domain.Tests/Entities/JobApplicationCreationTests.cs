using JobTracker.Domain.Common;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using JobTracker.Domain.ValueObjects;

namespace JobTracker.Domain.Tests.Entities;

public class JobApplicationCreationTests
{
    [Fact]
    public void Create_WithValidData_StartsInWishlistWithHistoryEntry()
    {
        var app = JobApplication.Create("  Canva  ", " Backend Developer ", "https://canva.com/careers/1",
            "Sydney", WorkMode.Hybrid, EmploymentType.FullTime, SalaryRange.Create(90_000, 110_000), "Referral from Sam");

        Assert.NotEqual(Guid.Empty, app.Id);
        Assert.Equal("Canva", app.Company);
        Assert.Equal("Backend Developer", app.JobTitle);
        Assert.Equal(WorkMode.Hybrid, app.WorkMode);
        Assert.Equal(EmploymentType.FullTime, app.EmploymentType);
        Assert.Equal(90_000, app.Salary!.Min);
        Assert.Equal(ApplicationStatus.Wishlist, app.Status);
        Assert.Null(app.AppliedOn);
        Assert.False(app.IsClosed);
        Assert.Empty(app.Interviews);

        var entry = Assert.Single(app.StatusHistory);
        Assert.Null(entry.FromStatus);
        Assert.Equal(ApplicationStatus.Wishlist, entry.ToStatus);
        Assert.Equal(app.Id, entry.JobApplicationId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutCompany_Throws(string? company)
    {
        var ex = Assert.Throws<DomainException>(() => JobApplication.Create(company!, "Developer"));
        Assert.Contains("Company", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutJobTitle_Throws(string? title)
    {
        var ex = Assert.Throws<DomainException>(() => JobApplication.Create("Canva", title!));
        Assert.Contains("JobTitle", ex.Message);
    }

    [Fact]
    public void Create_WithTooLongCompany_Throws()
    {
        var company = new string('x', JobApplication.CompanyMaxLength + 1);
        Assert.Throws<DomainException>(() => JobApplication.Create(company, "Developer"));
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://example.com/job")]
    [InlineData("/relative/path")]
    public void Create_WithInvalidUrl_Throws(string url)
    {
        Assert.Throws<DomainException>(() => JobApplication.Create("Canva", "Developer", jobUrl: url));
    }

    [Fact]
    public void Create_WithBlankOptionalFields_StoresNull()
    {
        var app = JobApplication.Create("Canva", "Developer", jobUrl: " ", location: "", notes: "  ");

        Assert.Null(app.JobUrl);
        Assert.Null(app.Location);
        Assert.Null(app.Notes);
    }

    [Fact]
    public void Create_WithUndefinedEnum_Throws()
    {
        Assert.Throws<DomainException>(() => JobApplication.Create("Canva", "Developer", workMode: (WorkMode)99));
    }

    [Fact]
    public void UpdateDetails_OnOpenApplication_UpdatesFields()
    {
        var app = TestData.NewApplication();

        app.UpdateDetails("Google", "SWE", null, "Remote", WorkMode.Remote, EmploymentType.Contract);

        Assert.Equal("Google", app.Company);
        Assert.Equal("SWE", app.JobTitle);
        Assert.Equal(WorkMode.Remote, app.WorkMode);
        Assert.NotNull(app.UpdatedAtUtc);
    }

    [Fact]
    public void UpdateDetails_OnClosedApplication_Throws()
    {
        var app = TestData.InStatus(ApplicationStatus.Rejected);

        Assert.Throws<DomainException>(() =>
            app.UpdateDetails("Google", "SWE", null, null, WorkMode.Remote, EmploymentType.FullTime));
    }

    [Fact]
    public void SetSalary_OnClosedApplication_Throws()
    {
        var app = TestData.InStatus(ApplicationStatus.Withdrawn);

        Assert.Throws<DomainException>(() => app.SetSalary(SalaryRange.Create(1, 2)));
    }

    [Fact]
    public void UpdateNotes_OnClosedApplication_IsAllowed()
    {
        var app = TestData.InStatus(ApplicationStatus.Rejected);

        app.UpdateNotes("Feedback: needed more system design depth.");

        Assert.Equal("Feedback: needed more system design depth.", app.Notes);
    }
}
