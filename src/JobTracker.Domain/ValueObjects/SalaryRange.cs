using JobTracker.Domain.Common;

namespace JobTracker.Domain.ValueObjects;

public sealed record SalaryRange
{
    public decimal? Min { get; }
    public decimal? Max { get; }
    public string Currency { get; }

    private SalaryRange(decimal? min, decimal? max, string currency)
    {
        Min = min;
        Max = max;
        Currency = currency;
    }

    public static SalaryRange Create(decimal? min, decimal? max, string currency = "AUD")
    {
        if (min is null && max is null)
            throw new DomainException("A salary range needs at least a minimum or a maximum.");
        if (min < 0 || max < 0)
            throw new DomainException("Salary cannot be negative.");
        if (min is not null && max is not null && min > max)
            throw new DomainException("Minimum salary cannot be greater than maximum salary.");

        var code = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
            throw new DomainException("Currency must be a 3-letter ISO code, e.g. AUD.");

        return new SalaryRange(min, max, code);
    }
}
