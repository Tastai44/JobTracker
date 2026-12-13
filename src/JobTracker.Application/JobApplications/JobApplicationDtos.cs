using JobTracker.Application.Common.Models;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.JobApplications;

public sealed record SalaryDto(decimal? Min, decimal? Max, string Currency = "AUD");

public sealed record CompanyRefDto(Guid Id, string Name);

public sealed record InterviewDto(
    Guid Id,
    InterviewType Type,
    DateTime ScheduledAtUtc,
    string? Location,
    string? Notes,
    InterviewOutcome Outcome);

public sealed record StatusChangeDto(
    Guid Id,
    ApplicationStatus? FromStatus,
    ApplicationStatus ToStatus,
    DateTime ChangedAtUtc,
    string? Note);

/// <summary>Row in the applications list.</summary>
public sealed record JobApplicationSummaryDto(
    Guid Id,
    CompanyRefDto Company,
    string JobTitle,
    string? Location,
    WorkMode WorkMode,
    EmploymentType EmploymentType,
    ApplicationStatus Status,
    DateOnly? AppliedOn,
    DateTime? ClosedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>Full application with its interviews and status history.</summary>
public sealed record JobApplicationDto(
    Guid Id,
    CompanyRefDto Company,
    string JobTitle,
    string? JobUrl,
    string? Location,
    WorkMode WorkMode,
    EmploymentType EmploymentType,
    SalaryDto? Salary,
    string? Notes,
    ApplicationStatus Status,
    bool IsClosed,
    IReadOnlyList<ApplicationStatus> AllowedNextStatuses,
    DateOnly? AppliedOn,
    DateTime? ClosedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    IReadOnlyList<InterviewDto> Interviews,
    IReadOnlyList<StatusChangeDto> StatusHistory);

public sealed record CreateJobApplicationRequest(
    Guid CompanyId,
    string JobTitle,
    string? JobUrl = null,
    string? Location = null,
    WorkMode WorkMode = WorkMode.Unspecified,
    EmploymentType EmploymentType = EmploymentType.Unspecified,
    SalaryDto? Salary = null,
    string? Notes = null,
    // If set, the application is created as Applied on this date instead of Wishlist.
    DateOnly? AppliedOn = null);

/// <summary>Replaces the editable details of an open application. Use the notes endpoint for closed ones.</summary>
public sealed record UpdateJobApplicationRequest(
    Guid CompanyId,
    string JobTitle,
    string? JobUrl = null,
    string? Location = null,
    WorkMode WorkMode = WorkMode.Unspecified,
    EmploymentType EmploymentType = EmploymentType.Unspecified,
    SalaryDto? Salary = null,
    string? Notes = null);

public sealed record ChangeStatusRequest(
    ApplicationStatus Status,
    string? Note = null,
    // Only used when moving to Applied; defaults to today (UTC).
    DateOnly? AppliedOn = null);

public sealed record UpdateNotesRequest(string? Notes);

public enum JobApplicationSort
{
    /// <summary>Most recently created or updated first.</summary>
    Recent = 0,
    AppliedOn = 1,
    Company = 2,
    JobTitle = 3,
    CreatedAt = 4,
}

public sealed record JobApplicationQuery
{
    /// <summary>Any of these statuses. Repeat the parameter for several: <c>?status=Applied&amp;status=Interviewing</c>.</summary>
    public ApplicationStatus[]? Status { get; init; }

    public Guid? CompanyId { get; init; }
    public WorkMode? WorkMode { get; init; }
    public EmploymentType? EmploymentType { get; init; }

    /// <summary>Applied on or after this date. Applications not yet applied for are excluded when set.</summary>
    public DateOnly? AppliedFrom { get; init; }

    /// <summary>Applied on or before this date. Applications not yet applied for are excluded when set.</summary>
    public DateOnly? AppliedTo { get; init; }

    /// <summary>Case-insensitive match on job title or company name.</summary>
    public string? Search { get; init; }

    /// <summary>When false (the default), closed applications are included.</summary>
    public bool OpenOnly { get; init; }

    public JobApplicationSort Sort { get; init; } = JobApplicationSort.Recent;
    public bool Descending { get; init; } = true;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = Paging.DefaultPageSize;
}
