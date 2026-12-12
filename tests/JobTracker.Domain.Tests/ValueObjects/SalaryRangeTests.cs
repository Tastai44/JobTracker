using JobTracker.Domain.Common;
using JobTracker.Domain.ValueObjects;

namespace JobTracker.Domain.Tests.ValueObjects;

public class SalaryRangeTests
{
    [Fact]
    public void Create_WithValidRange_NormalisesCurrency()
    {
        var salary = SalaryRange.Create(80_000, 95_000, " usd ");

        Assert.Equal(80_000, salary.Min);
        Assert.Equal(95_000, salary.Max);
        Assert.Equal("USD", salary.Currency);
    }

    [Fact]
    public void Create_DefaultsToAud()
    {
        Assert.Equal("AUD", SalaryRange.Create(70_000, null).Currency);
    }

    [Fact]
    public void Create_WithOnlyMax_IsAllowed()
    {
        var salary = SalaryRange.Create(null, 120_000);

        Assert.Null(salary.Min);
        Assert.Equal(120_000, salary.Max);
    }

    [Fact]
    public void Create_WithNoBounds_Throws()
    {
        Assert.Throws<DomainException>(() => SalaryRange.Create(null, null));
    }

    [Fact]
    public void Create_MinGreaterThanMax_Throws()
    {
        Assert.Throws<DomainException>(() => SalaryRange.Create(100_000, 90_000));
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(null, -1)]
    public void Create_Negative_Throws(int? min, int? max)
    {
        Assert.Throws<DomainException>(() => SalaryRange.Create(min, max));
    }

    [Theory]
    [InlineData("")]
    [InlineData("AU")]
    [InlineData("AUDX")]
    [InlineData("A1D")]
    public void Create_InvalidCurrency_Throws(string currency)
    {
        Assert.Throws<DomainException>(() => SalaryRange.Create(1, 2, currency));
    }

    [Fact]
    public void Equality_IsByValue()
    {
        Assert.Equal(SalaryRange.Create(1, 2, "AUD"), SalaryRange.Create(1, 2, "aud"));
    }
}
