namespace JobTracker.Application.Companies;

public sealed record CompanyDto(
    Guid Id,
    string Name,
    string? Website,
    string? Industry,
    string? Location,
    string? Notes,
    int ApplicationCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record CreateCompanyRequest(
    string Name,
    string? Website = null,
    string? Industry = null,
    string? Location = null,
    string? Notes = null);

public sealed record UpdateCompanyRequest(
    string Name,
    string? Website = null,
    string? Industry = null,
    string? Location = null,
    string? Notes = null);

public sealed record CompanyQuery
{
    /// <summary>Case-insensitive match on the company name.</summary>
    public string? Search { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = Common.Models.Paging.DefaultPageSize;
}
