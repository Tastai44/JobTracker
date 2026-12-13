using JobTracker.Application.Companies;

namespace JobTracker.Application.Tests.Validation;

public class CompanyValidatorTests
{
    private readonly CreateCompanyRequestValidator _create = new();
    private readonly UpdateCompanyRequestValidator _update = new();

    [Fact]
    public void Create_ValidRequest_Passes()
    {
        var result = _create.Validate(new CreateCompanyRequest("Atlassian", "https://atlassian.com", "Software", "Sydney", "Notes"));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_MissingName_Fails(string? name)
    {
        var result = _create.Validate(new CreateCompanyRequest(name!));

        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
    }

    [Fact]
    public void Create_TooLongFields_Fail()
    {
        var result = _create.Validate(new CreateCompanyRequest(new string('x', 201), Industry: new string('x', 101)));

        Assert.Contains(result.Errors, e => e.PropertyName == "Name");
        Assert.Contains(result.Errors, e => e.PropertyName == "Industry");
    }

    [Fact]
    public void Update_InvalidWebsite_Fails()
    {
        var result = _update.Validate(new UpdateCompanyRequest("Atlassian", "atlassian.com"));

        Assert.Contains(result.Errors, e => e.PropertyName == "Website");
    }

    [Fact]
    public void Query_InvalidPaging_Fails()
    {
        var result = new CompanyQueryValidator().Validate(new CompanyQuery { Page = 0, PageSize = 0 });

        Assert.Equal(2, result.Errors.Count);
    }
}
