using JobTracker.Domain.Common;
using JobTracker.Domain.Entities;

namespace JobTracker.Domain.Tests.Entities;

public class CompanyTests
{
    [Fact]
    public void Create_WithValidData_TrimsAndNormalizes()
    {
        var company = Company.Create(TestData.OwnerId, "  Atlassian ", "https://atlassian.com", " Software ", "Sydney", "Great culture");

        Assert.NotEqual(Guid.Empty, company.Id);
        Assert.Equal(TestData.OwnerId, company.OwnerId);
        Assert.Equal("Atlassian", company.Name);
        Assert.Equal("ATLASSIAN", company.NormalizedName);
        Assert.Equal("https://atlassian.com", company.Website);
        Assert.Equal("Software", company.Industry);
        Assert.Null(company.UpdatedAtUtc);
    }

    [Fact]
    public void Create_WithoutOwner_Throws()
    {
        var ex = Assert.Throws<DomainException>(() => Company.Create(Guid.Empty, "Atlassian"));
        Assert.Contains("OwnerId", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutName_Throws(string? name)
    {
        var ex = Assert.Throws<DomainException>(() => Company.Create(TestData.OwnerId, name!));
        Assert.Contains("Name", ex.Message);
    }

    [Fact]
    public void Create_WithTooLongName_Throws()
    {
        Assert.Throws<DomainException>(() => Company.Create(TestData.OwnerId, new string('x', Company.NameMaxLength + 1)));
    }

    [Theory]
    [InlineData("atlassian.com")]
    [InlineData("ftp://atlassian.com")]
    public void Create_WithInvalidWebsite_Throws(string website)
    {
        Assert.Throws<DomainException>(() => Company.Create(TestData.OwnerId, "Atlassian", website));
    }

    [Fact]
    public void Update_ChangesFieldsAndTouches()
    {
        var company = Company.Create(TestData.OwnerId, "Atlassian", industry: "Software");

        company.Update("Canva", null, " ", "Melbourne", null);

        Assert.Equal("Canva", company.Name);
        Assert.Equal("CANVA", company.NormalizedName);
        Assert.Null(company.Industry);
        Assert.Equal("Melbourne", company.Location);
        Assert.NotNull(company.UpdatedAtUtc);
    }
}
