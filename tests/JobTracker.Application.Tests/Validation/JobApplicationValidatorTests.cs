using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Tests.Validation;

public class JobApplicationValidatorTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();
    private readonly CreateJobApplicationRequestValidator _create = new();

    [Fact]
    public void Create_MinimalValidRequest_Passes()
    {
        Assert.True(_create.Validate(new CreateJobApplicationRequest(CompanyId, "Engineer")).IsValid);
    }

    [Fact]
    public void Create_FullValidRequest_Passes()
    {
        var request = new CreateJobApplicationRequest(CompanyId, "Engineer", "https://example.com/job", "Sydney",
            WorkMode.Hybrid, EmploymentType.FullTime, new SalaryDto(90_000, 110_000, "aud"), "Notes",
            DateOnly.FromDateTime(DateTime.UtcNow));

        var result = _create.Validate(request);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void Create_MissingRequiredFields_Fails()
    {
        var result = _create.Validate(new CreateJobApplicationRequest(Guid.Empty, " "));

        Assert.Contains(result.Errors, e => e.PropertyName == "CompanyId");
        Assert.Contains(result.Errors, e => e.PropertyName == "JobTitle");
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://example.com")]
    [InlineData("/relative")]
    public void Create_InvalidUrl_Fails(string url)
    {
        var result = _create.Validate(new CreateJobApplicationRequest(CompanyId, "Engineer", JobUrl: url));

        Assert.Contains(result.Errors, e => e.PropertyName == "JobUrl");
    }

    [Fact]
    public void Create_UndefinedEnum_Fails()
    {
        var result = _create.Validate(new CreateJobApplicationRequest(CompanyId, "Engineer", WorkMode: (WorkMode)42));

        Assert.Contains(result.Errors, e => e.PropertyName == "WorkMode");
    }

    [Fact]
    public void Create_FutureAppliedOn_Fails()
    {
        var result = _create.Validate(new CreateJobApplicationRequest(CompanyId, "Engineer",
            AppliedOn: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7)));

        Assert.Contains(result.Errors, e => e.PropertyName == "AppliedOn");
    }

    [Theory]
    [InlineData(null, null, "AUD", "Salary.Min")]
    [InlineData(-1, null, "AUD", "Salary.Min")]
    [InlineData(200, 100, "AUD", "Salary.Max")]
    [InlineData(100, 200, "AU", "Salary.Currency")]
    [InlineData(100, 200, "A1D", "Salary.Currency")]
    public void Create_InvalidSalary_Fails(int? min, int? max, string currency, string expectedProperty)
    {
        var result = _create.Validate(new CreateJobApplicationRequest(CompanyId, "Engineer",
            Salary: new SalaryDto(min, max, currency)));

        Assert.Contains(result.Errors, e => e.PropertyName == expectedProperty);
    }

    [Fact]
    public void Create_SalaryWithTooManyDecimals_Fails()
    {
        var result = _create.Validate(new CreateJobApplicationRequest(CompanyId, "Engineer",
            Salary: new SalaryDto(100.123m, null)));

        Assert.Contains(result.Errors, e => e.PropertyName == "Salary.Min");
    }

    [Fact]
    public void Query_InvalidPaging_Fails()
    {
        var result = new JobApplicationQueryValidator().Validate(new JobApplicationQuery { Page = 0, PageSize = 101 });

        Assert.Contains(result.Errors, e => e.PropertyName == "Page");
        Assert.Contains(result.Errors, e => e.PropertyName == "PageSize");
    }

    [Fact]
    public void ChangeStatus_UndefinedStatus_Fails()
    {
        var result = new ChangeStatusRequestValidator().Validate(new ChangeStatusRequest((ApplicationStatus)99));

        Assert.Contains(result.Errors, e => e.PropertyName == "Status");
    }
}
