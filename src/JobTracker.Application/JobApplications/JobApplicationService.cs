using FluentValidation;
using FluentValidation.Results;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Application.Common.Models;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using JobTracker.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.JobApplications;

public interface IJobApplicationService
{
    Task<PagedResult<JobApplicationSummaryDto>> ListAsync(JobApplicationQuery query, CancellationToken cancellationToken = default);
    Task<JobApplicationDto> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<JobApplicationDto> CreateAsync(CreateJobApplicationRequest request, CancellationToken cancellationToken = default);
    Task<JobApplicationDto> UpdateAsync(Guid id, UpdateJobApplicationRequest request, CancellationToken cancellationToken = default);
    Task<JobApplicationDto> UpdateNotesAsync(Guid id, UpdateNotesRequest request, CancellationToken cancellationToken = default);
    Task<JobApplicationDto> ChangeStatusAsync(Guid id, ChangeStatusRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StatusChangeDto>> GetStatusHistoryAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <remarks>
/// Every query is limited to the current user's applications and companies by the ownership query filters on the
/// database context: another user's application is reported as not found, and their companies can't be referenced.
/// </remarks>
public sealed class JobApplicationService(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IValidator<JobApplicationQuery> queryValidator,
    IValidator<CreateJobApplicationRequest> createValidator,
    IValidator<UpdateJobApplicationRequest> updateValidator,
    IValidator<UpdateNotesRequest> notesValidator,
    IValidator<ChangeStatusRequest> statusValidator) : IJobApplicationService
{
    private static readonly ApplicationStatus[] AllStatuses = Enum.GetValues<ApplicationStatus>();

    public async Task<PagedResult<JobApplicationSummaryDto>> ListAsync(
        JobApplicationQuery query, CancellationToken cancellationToken = default)
    {
        await queryValidator.ValidateAndThrowAsync(query, cancellationToken);

        var rows =
            from a in db.JobApplications.AsNoTracking()
            join c in db.Companies.AsNoTracking() on a.CompanyId equals c.Id
            select new { Application = a, Company = c };

        if (query.Status is { Length: > 0 } statuses)
        {
            var distinct = statuses.Distinct().ToArray();
            rows = rows.Where(r => distinct.Contains(r.Application.Status));
        }
        if (query.CompanyId is { } companyId)
            rows = rows.Where(r => r.Application.CompanyId == companyId);
        if (query.WorkMode is { } workMode)
            rows = rows.Where(r => r.Application.WorkMode == workMode);
        if (query.EmploymentType is { } employmentType)
            rows = rows.Where(r => r.Application.EmploymentType == employmentType);
        if (query.AppliedFrom is { } appliedFrom)
            rows = rows.Where(r => r.Application.AppliedOn >= appliedFrom);
        if (query.AppliedTo is { } appliedTo)
            rows = rows.Where(r => r.Application.AppliedOn <= appliedTo);
        if (query.OpenOnly)
            rows = rows.Where(r => r.Application.ClosedAtUtc == null);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // Both sides are served by trigram indexes: upper(job_title) and companies.normalized_name.
            var pattern = SearchPattern.Contains(query.Search);
            rows = rows.Where(r =>
                EF.Functions.Like(r.Application.JobTitle.ToUpper(), pattern, SearchPattern.Escape)
                || EF.Functions.Like(r.Company.NormalizedName, pattern, SearchPattern.Escape));
        }

        // Every sort ends with the id, so the order is total and pages never repeat or skip rows.
        rows = (query.Sort, query.Descending) switch
        {
            (JobApplicationSort.AppliedOn, true) => rows.OrderByDescending(r => r.Application.AppliedOn).ThenByDescending(r => r.Application.CreatedAtUtc).ThenByDescending(r => r.Application.Id),
            (JobApplicationSort.AppliedOn, false) => rows.OrderBy(r => r.Application.AppliedOn).ThenBy(r => r.Application.CreatedAtUtc).ThenBy(r => r.Application.Id),
            (JobApplicationSort.Company, true) => rows.OrderByDescending(r => r.Company.NormalizedName).ThenByDescending(r => r.Application.CreatedAtUtc).ThenByDescending(r => r.Application.Id),
            (JobApplicationSort.Company, false) => rows.OrderBy(r => r.Company.NormalizedName).ThenBy(r => r.Application.CreatedAtUtc).ThenBy(r => r.Application.Id),
            (JobApplicationSort.JobTitle, true) => rows.OrderByDescending(r => r.Application.JobTitle).ThenByDescending(r => r.Application.CreatedAtUtc).ThenByDescending(r => r.Application.Id),
            (JobApplicationSort.JobTitle, false) => rows.OrderBy(r => r.Application.JobTitle).ThenBy(r => r.Application.CreatedAtUtc).ThenBy(r => r.Application.Id),
            (JobApplicationSort.CreatedAt, true) => rows.OrderByDescending(r => r.Application.CreatedAtUtc).ThenByDescending(r => r.Application.Id),
            (JobApplicationSort.CreatedAt, false) => rows.OrderBy(r => r.Application.CreatedAtUtc).ThenBy(r => r.Application.Id),
            (_, true) => rows.OrderByDescending(r => r.Application.UpdatedAtUtc ?? r.Application.CreatedAtUtc).ThenByDescending(r => r.Application.Id),
            (_, false) => rows.OrderBy(r => r.Application.UpdatedAtUtc ?? r.Application.CreatedAtUtc).ThenBy(r => r.Application.Id),
        };

        return await rows
            .Select(r => new JobApplicationSummaryDto(
                r.Application.Id,
                new CompanyRefDto(r.Company.Id, r.Company.Name),
                r.Application.JobTitle,
                r.Application.Location,
                r.Application.WorkMode,
                r.Application.EmploymentType,
                r.Application.Status,
                r.Application.AppliedOn,
                r.Application.ClosedAtUtc,
                r.Application.CreatedAtUtc,
                r.Application.UpdatedAtUtc))
            .ToPagedResultAsync(query.Page, query.PageSize, cancellationToken);
    }

    public async Task<JobApplicationDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(id, tracking: false, cancellationToken);
        return await ToDtoAsync(application, cancellationToken);
    }

    public async Task<JobApplicationDto> CreateAsync(
        CreateJobApplicationRequest request, CancellationToken cancellationToken = default)
    {
        await createValidator.ValidateAndThrowAsync(request, cancellationToken);
        await EnsureCompanyExistsAsync(request.CompanyId, cancellationToken);

        var application = JobApplication.Create(
            currentUser.RequiredUserId(),
            request.CompanyId,
            request.JobTitle,
            request.JobUrl,
            request.Location,
            request.WorkMode,
            request.EmploymentType,
            ToSalary(request.Salary),
            request.Notes);
        if (request.AppliedOn is { } appliedOn)
            application.MarkAsApplied(appliedOn);

        db.JobApplications.Add(application);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(application.Id, cancellationToken);
    }

    public async Task<JobApplicationDto> UpdateAsync(
        Guid id, UpdateJobApplicationRequest request, CancellationToken cancellationToken = default)
    {
        await updateValidator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(id, tracking: true, cancellationToken);
        if (request.CompanyId != application.CompanyId)
            await EnsureCompanyExistsAsync(request.CompanyId, cancellationToken);

        application.UpdateDetails(
            request.CompanyId,
            request.JobTitle,
            request.JobUrl,
            request.Location,
            request.WorkMode,
            request.EmploymentType);
        application.SetSalary(ToSalary(request.Salary));
        application.UpdateNotes(request.Notes);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<JobApplicationDto> UpdateNotesAsync(
        Guid id, UpdateNotesRequest request, CancellationToken cancellationToken = default)
    {
        await notesValidator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(id, tracking: true, cancellationToken);

        application.UpdateNotes(request.Notes);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<JobApplicationDto> ChangeStatusAsync(
        Guid id, ChangeStatusRequest request, CancellationToken cancellationToken = default)
    {
        await statusValidator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(id, tracking: true, cancellationToken);

        if (request.Status == ApplicationStatus.Applied && request.AppliedOn is { } appliedOn)
            application.MarkAsApplied(appliedOn, request.Note);
        else
            application.ChangeStatus(request.Status, request.Note);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    /// <summary>Every status the application has been in, oldest first. The first entry has no <c>FromStatus</c>.</summary>
    public async Task<IReadOnlyList<StatusChangeDto>> GetStatusHistoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        // Reached through the (owner-filtered) application, so another user's history is never returned.
        var history = await db.JobApplications.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => a.StatusHistory
                .OrderBy(s => s.ChangedAtUtc)
                .Select(s => new StatusChangeDto(s.Id, s.FromStatus, s.ToStatus, s.ChangedAtUtc, s.Note))
                .ToList())
            .SingleOrDefaultAsync(cancellationToken);

        return history ?? throw new NotFoundException(nameof(JobApplication), id);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var deleted = await db.JobApplications.Where(a => a.Id == id).ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
            throw new NotFoundException(nameof(JobApplication), id);
    }

    private async Task<JobApplication> LoadAsync(Guid id, bool tracking, CancellationToken cancellationToken)
    {
        IQueryable<JobApplication> query = db.JobApplications
            .Include(a => a.Interviews)
            .Include(a => a.StatusHistory);
        if (!tracking)
            query = query.AsNoTracking();

        return await query.SingleOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(JobApplication), id);
    }

    private async Task EnsureCompanyExistsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (!await db.Companies.AnyAsync(c => c.Id == companyId, cancellationToken))
            throw new ValidationException([
                new ValidationFailure(nameof(CreateJobApplicationRequest.CompanyId), $"Company '{companyId}' does not exist.")
            ]);
    }

    private static SalaryRange? ToSalary(SalaryDto? salary) =>
        salary is null ? null : SalaryRange.Create(salary.Min, salary.Max, salary.Currency);

    private async Task<JobApplicationDto> ToDtoAsync(JobApplication a, CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking()
            .Where(c => c.Id == a.CompanyId)
            .Select(c => new CompanyRefDto(c.Id, c.Name))
            .SingleAsync(cancellationToken);

        return new JobApplicationDto(
            a.Id,
            company,
            a.JobTitle,
            a.JobUrl,
            a.Location,
            a.WorkMode,
            a.EmploymentType,
            a.Salary is null ? null : new SalaryDto(a.Salary.Min, a.Salary.Max, a.Salary.Currency),
            a.Notes,
            a.Status,
            a.IsClosed,
            AllStatuses.Where(s => JobApplication.CanTransition(a.Status, s)).ToList(),
            a.AppliedOn,
            a.ClosedAtUtc,
            a.CreatedAtUtc,
            a.UpdatedAtUtc,
            a.Interviews
                .OrderBy(i => i.ScheduledAtUtc)
                .Select(i => new InterviewDto(i.Id, i.Type, i.ScheduledAtUtc, i.Location, i.Notes, i.Outcome))
                .ToList(),
            a.StatusHistory
                .OrderBy(s => s.ChangedAtUtc)
                .Select(s => new StatusChangeDto(s.Id, s.FromStatus, s.ToStatus, s.ChangedAtUtc, s.Note))
                .ToList());
    }
}
