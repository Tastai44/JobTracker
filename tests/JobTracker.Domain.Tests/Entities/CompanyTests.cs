using JobTracker.Domain.Common;
using JobTracker.Domain.Entities;

namespace JobTracker.Domain.Tests.Entities;

public class CompanyTests
{
    [Fact]
    public void Create_WithValidData_TrimsAndNormalizes()
    {
        var company = Company.Create("  Atlassian ", "https://atlassian.com", " Software ", "Sydney", "Great culture");

        Assert.NotEqual(Guid.Empty, company.Id);
        Assert.Equal("Atlassian", company.Name);
        Assert.Equal("ATLASSIAN", company.NormalizedName);
        Assert.Equal("https://atlassian.com", company.Website);
        Assert.Equal("Software", company.Industry);
        Assert.Null(company.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutName_Throws(string? name)
    {
        var ex = Assert.Throws<DomainException>(() => Company.Create(name!));
        Assert.Contains("Name", ex.Message);
    }

    [Fact]
    public void Create_WithTooLongName_Throws()
    {
        Assert.Throws<DomainException>(() => Company.Create(new string('x', Company.NameMaxLength + 1)));
    }

    [Theory]
    [InlineData("atlassian.com")]
    [InlineData("ftp://atlassian.com")]
    public void Create_WithInvalidWebsite_Throws(string website)
    {
        Assert.Throws<DomainException>(() => Company.Create("Atlassian", website));
    }

    [Fact]
    public void Update_ChangesFieldsAndTouches()
    {
        var company = Company.Create("Atlassian", industry: "Software");

        company.Update("Canva", null, " ", "Melbourne", null);

        Assert.Equal("Canva", company.Name);
        Assert.Equal("CANVA", company.NormalizedName);
        Assert.Null(company.Industry);
        Assert.Equal("Melbourne", company.Location);
        Assert.NotNull(company.UpdatedAtUtc);
    }
}
