using System.Linq.Expressions;
using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Application.Common.Models;
using JobTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Companies;

public interface ICompanyService
{
    Task<PagedResult<CompanyDto>> ListAsync(CompanyQuery query, CancellationToken cancellationToken = default);
    Task<CompanyDto> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<CompanyDto> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken = default);
    Task<CompanyDto> UpdateAsync(Guid id, UpdateCompanyRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <remarks>
/// Every query is limited to the current user's companies by the ownership query filter on the database context,
/// so another user's company is reported as not found and names only need to be unique per user.
/// </remarks>
public sealed class CompanyService(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IValidator<CompanyQuery> queryValidator,
    IValidator<CreateCompanyRequest> createValidator,
    IValidator<UpdateCompanyRequest> updateValidator) : ICompanyService
{
    public async Task<PagedResult<CompanyDto>> ListAsync(CompanyQuery query, CancellationToken cancellationToken = default)
    {
        await queryValidator.ValidateAndThrowAsync(query, cancellationToken);

        var companies = db.Companies.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = SearchPattern.Contains(query.Search);
            companies = companies.Where(c => EF.Functions.Like(c.NormalizedName, pattern, SearchPattern.Escape));
        }
        if (!string.IsNullOrWhiteSpace(query.Industry))
        {
            var pattern = SearchPattern.Contains(query.Industry);
            companies = companies.Where(c => c.Industry != null && EF.Functions.Like(c.Industry.ToUpper(), pattern, SearchPattern.Escape));
        }

        // Every sort ends with the id, so the order is total and pages never repeat or skip rows.
        companies = (query.Sort, query.Descending) switch
        {
            (CompanySort.ApplicationCount, false) => companies
                .OrderBy(c => db.JobApplications.Count(a => a.CompanyId == c.Id)).ThenBy(c => c.NormalizedName).ThenBy(c => c.Id),
            (CompanySort.ApplicationCount, true) => companies
                .OrderByDescending(c => db.JobApplications.Count(a => a.CompanyId == c.Id)).ThenBy(c => c.NormalizedName).ThenBy(c => c.Id),
            (CompanySort.Recent, false) => companies.OrderBy(c => c.UpdatedAtUtc ?? c.CreatedAtUtc).ThenBy(c => c.Id),
            (CompanySort.Recent, true) => companies.OrderByDescending(c => c.UpdatedAtUtc ?? c.CreatedAtUtc).ThenByDescending(c => c.Id),
            (_, true) => companies.OrderByDescending(c => c.NormalizedName).ThenByDescending(c => c.Id),
            _ => companies.OrderBy(c => c.NormalizedName).ThenBy(c => c.Id),
        };

        return await companies
            .Select(ToDto())
            .ToPagedResultAsync(query.Page, query.PageSize, cancellationToken);
    }

    public async Task<CompanyDto> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.Companies.AsNoTracking().Where(c => c.Id == id).Select(ToDto()).SingleOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException(nameof(Company), id);

    public async Task<CompanyDto> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken = default)
    {
        await createValidator.ValidateAndThrowAsync(request, cancellationToken);
        await EnsureNameIsUniqueAsync(request.Name, excludeId: null, cancellationToken);

        var company = Company.Create(
            currentUser.RequiredUserId(), request.Name, request.Website, request.Industry, request.Location, request.Notes);
        db.Companies.Add(company);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(company.Id, cancellationToken);
    }

    public async Task<CompanyDto> UpdateAsync(Guid id, UpdateCompanyRequest request, CancellationToken cancellationToken = default)
    {
        await updateValidator.ValidateAndThrowAsync(request, cancellationToken);

        var company = await db.Companies.SingleOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Company), id);
        await EnsureNameIsUniqueAsync(request.Name, excludeId: id, cancellationToken);

        company.Update(request.Name, request.Website, request.Industry, request.Location, request.Notes);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var company = await db.Companies.SingleOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Company), id);

        var applicationCount = await db.JobApplications.CountAsync(a => a.CompanyId == id, cancellationToken);
        if (applicationCount > 0)
            throw new ConflictException(
                $"Company '{company.Name}' has {applicationCount} job application(s). Delete or move them first.");

        db.Companies.Remove(company);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureNameIsUniqueAsync(string name, Guid? excludeId, CancellationToken cancellationToken)
    {
        var normalized = Company.Normalize(name);
        var taken = await db.Companies.AnyAsync(
            c => c.NormalizedName == normalized && (excludeId == null || c.Id != excludeId), cancellationToken);
        if (taken)
            throw new ConflictException($"A company named '{name.Trim()}' already exists.");
    }

    private Expression<Func<Company, CompanyDto>> ToDto() => c => new CompanyDto(
        c.Id,
        c.Name,
        c.Website,
        c.Industry,
        c.Location,
        c.Notes,
        db.JobApplications.Count(a => a.CompanyId == c.Id),
        c.CreatedAtUtc,
        c.UpdatedAtUtc);
}
