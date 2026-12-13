using System.Linq.Expressions;
using FluentValidation;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Application.Common.Models;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Interviews;

/// <summary>An interview with enough of its application and company to show in a calendar or list.</summary>
public sealed record InterviewListItemDto(
    Guid Id,
    Guid ApplicationId,
    string JobTitle,
    CompanyRefDto Company,
    ApplicationStatus ApplicationStatus,
    InterviewType Type,
    DateTime ScheduledAtUtc,
    string? Location,
    InterviewOutcome Outcome);

/// <summary>Interviews across all of the current user's applications.</summary>
public sealed record InterviewQuery
{
    /// <summary>Scheduled at or after this time (UTC).</summary>
    public DateTime? From { get; init; }

    /// <summary>Scheduled before this time (UTC, exclusive).</summary>
    public DateTime? To { get; init; }

    /// <summary>Any of these outcomes. Repeat the parameter for several.</summary>
    public InterviewOutcome[]? Outcome { get; init; }

    /// <summary>Any of these types. Repeat the parameter for several.</summary>
    public InterviewType[]? Type { get; init; }

    public Guid? ApplicationId { get; init; }
    public Guid? CompanyId { get; init; }

    /// <summary>By scheduled time; earliest first unless set.</summary>
    public bool Descending { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = Paging.DefaultPageSize;
}

public sealed record UpcomingInterviewQuery
{
    public const int MaxDays = 365;

    /// <summary>How far ahead to look, from now.</summary>
    public int Days { get; init; } = 14;

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = Paging.DefaultPageSize;
}

public sealed class InterviewQueryValidator : AbstractValidator<InterviewQuery>
{
    public InterviewQueryValidator()
    {
        RuleForEach(x => x.Outcome).IsInEnum();
        RuleForEach(x => x.Type).IsInEnum();
        RuleFor(x => x.To).GreaterThan(x => x.From!.Value)
            .When(x => x.From is not null && x.To is not null)
            .WithMessage("'To' must be after 'From'.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, Paging.MaxPageSize);
    }
}

public sealed class UpcomingInterviewQueryValidator : AbstractValidator<UpcomingInterviewQuery>
{
    public UpcomingInterviewQueryValidator()
    {
        RuleFor(x => x.Days).InclusiveBetween(1, UpcomingInterviewQuery.MaxDays);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, Paging.MaxPageSize);
    }
}

public interface IInterviewQueryService
{
    Task<PagedResult<InterviewListItemDto>> ListAsync(InterviewQuery query, CancellationToken cancellationToken = default);
    Task<PagedResult<InterviewListItemDto>> UpcomingAsync(UpcomingInterviewQuery query, CancellationToken cancellationToken = default);
}

/// <remarks>
/// Interviews have no owner of their own: every query joins them to their (owner-filtered) application, so only the
/// current user's interviews are returned.
/// </remarks>
public sealed class InterviewQueryService(
    IApplicationDbContext db,
    TimeProvider clock,
    IValidator<InterviewQuery> queryValidator,
    IValidator<UpcomingInterviewQuery> upcomingValidator) : IInterviewQueryService
{
    public async Task<PagedResult<InterviewListItemDto>> ListAsync(InterviewQuery query, CancellationToken cancellationToken = default)
    {
        await queryValidator.ValidateAndThrowAsync(query, cancellationToken);

        var rows = Rows();
        if (query.From is { } from)
        {
            var fromUtc = ToUtc(from);
            rows = rows.Where(r => r.Interview.ScheduledAtUtc >= fromUtc);
        }
        if (query.To is { } to)
        {
            var toUtc = ToUtc(to);
            rows = rows.Where(r => r.Interview.ScheduledAtUtc < toUtc);
        }
        if (query.Outcome is { Length: > 0 } outcomes)
        {
            var distinct = outcomes.Distinct().ToArray();
            rows = rows.Where(r => distinct.Contains(r.Interview.Outcome));
        }
        if (query.Type is { Length: > 0 } types)
        {
            var distinct = types.Distinct().ToArray();
            rows = rows.Where(r => distinct.Contains(r.Interview.Type));
        }
        if (query.ApplicationId is { } applicationId)
            rows = rows.Where(r => r.Application.Id == applicationId);
        if (query.CompanyId is { } companyId)
            rows = rows.Where(r => r.Application.CompanyId == companyId);

        rows = query.Descending
            ? rows.OrderByDescending(r => r.Interview.ScheduledAtUtc).ThenByDescending(r => r.Interview.Id)
            : rows.OrderBy(r => r.Interview.ScheduledAtUtc).ThenBy(r => r.Interview.Id);

        return await rows.Select(ToDto).ToPagedResultAsync(query.Page, query.PageSize, cancellationToken);
    }

    /// <summary>Pending interviews from now until <see cref="UpcomingInterviewQuery.Days"/> ahead, earliest first.</summary>
    public async Task<PagedResult<InterviewListItemDto>> UpcomingAsync(
        UpcomingInterviewQuery query, CancellationToken cancellationToken = default)
    {
        await upcomingValidator.ValidateAndThrowAsync(query, cancellationToken);

        var now = clock.GetUtcNow().UtcDateTime;
        var until = now.AddDays(query.Days);

        return await Rows()
            .Where(r => r.Interview.Outcome == InterviewOutcome.Pending
                && r.Interview.ScheduledAtUtc >= now && r.Interview.ScheduledAtUtc < until)
            .OrderBy(r => r.Interview.ScheduledAtUtc).ThenBy(r => r.Interview.Id)
            .Select(ToDto)
            .ToPagedResultAsync(query.Page, query.PageSize, cancellationToken);
    }

    /// <summary>
    /// Interviews joined to their application (owner-filtered) and company. Filters and sorts work on the entities;
    /// <see cref="ToDto"/> projects only the needed columns at the end.
    /// </summary>
    private IQueryable<Row> Rows() =>
        from i in db.Interviews.AsNoTracking()
        join a in db.JobApplications.AsNoTracking() on i.JobApplicationId equals a.Id
        join c in db.Companies.AsNoTracking() on a.CompanyId equals c.Id
        select new Row { Interview = i, Application = a, Company = c };

    private static readonly Expression<Func<Row, InterviewListItemDto>> ToDto = r => new InterviewListItemDto(
        r.Interview.Id, r.Application.Id, r.Application.JobTitle, new CompanyRefDto(r.Company.Id, r.Company.Name),
        r.Application.Status, r.Interview.Type, r.Interview.ScheduledAtUtc, r.Interview.Location, r.Interview.Outcome);

    private sealed class Row
    {
        public Interview Interview { get; init; } = null!;
        public JobApplication Application { get; init; } = null!;
        public Company Company { get; init; } = null!;
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
