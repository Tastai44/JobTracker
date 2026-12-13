using FluentValidation;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Application.Interviews;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Dashboard;

public sealed class DashboardQueryValidator : AbstractValidator<DashboardQuery>
{
    public DashboardQueryValidator()
    {
        RuleFor(x => x.Months).InclusiveBetween(1, DashboardQuery.MaxMonths);
        RuleFor(x => x.NextInterviews).InclusiveBetween(0, DashboardQuery.MaxNextInterviews);
    }
}

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(DashboardQuery query, CancellationToken cancellationToken = default);
}

/// <remarks>
/// Every figure is aggregated in PostgreSQL (no rows are loaded to be counted in memory) and is limited to the current
/// user by the ownership query filter on applications. Interviews are counted through their application.
/// Dates are UTC.
/// </remarks>
public sealed class DashboardService(
    IApplicationDbContext db,
    IInterviewQueryService interviewQueries,
    TimeProvider clock,
    IValidator<DashboardQuery> validator) : IDashboardService
{
    private static readonly ApplicationStatus[] WorkflowOrder = Enum.GetValues<ApplicationStatus>();

    public async Task<DashboardDto> GetAsync(DashboardQuery query, CancellationToken cancellationToken = default)
    {
        await validator.ValidateAndThrowAsync(query, cancellationToken);

        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var applications = db.JobApplications.AsNoTracking();

        // 1. Applications per status (index-only scan on (owner_id, status)). Totals are derived from it.
        var statusCounts = await applications
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);
        var byStatus = WorkflowOrder.Select(s => new StatusCountDto(s, statusCounts.GetValueOrDefault(s))).ToList();
        var total = byStatus.Sum(s => s.Count);
        var closed = byStatus.Where(s => JobApplication.IsTerminal(s.Status)).Sum(s => s.Count);

        // 2. Applications per applied date, over the longest window needed ((owner_id, applied_on) index).
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-(query.Months - 1));
        var last30Start = today.AddDays(-29);
        var windowStart = firstMonth < last30Start ? firstMonth : last30Start;
        var appliedPerDay = await applications
            .Where(a => a.AppliedOn >= windowStart && a.AppliedOn <= today)
            .GroupBy(a => a.AppliedOn!.Value)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var appliedByMonth = Enumerable.Range(0, query.Months)
            .Select(i => firstMonth.AddMonths(i))
            .Select(m => new MonthlyCountDto(m.Year, m.Month,
                appliedPerDay.Where(d => d.Day.Year == m.Year && d.Day.Month == m.Month).Sum(d => d.Count)))
            .ToList();
        var totals = new ApplicationTotalsDto(
            total,
            total - closed,
            closed,
            appliedPerDay.Where(d => d.Day > today.AddDays(-7)).Sum(d => d.Count),
            appliedPerDay.Where(d => d.Day >= last30Start).Sum(d => d.Count));

        // 3. Conversion funnel, in one aggregate over applied applications.
        var funnel = await applications
            .Where(a => a.AppliedOn != null)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Applied = g.Count(),
                Responded = g.Count(a => a.Status == ApplicationStatus.Interviewing || a.Status == ApplicationStatus.Offer
                    || a.Status == ApplicationStatus.Accepted || a.Status == ApplicationStatus.Declined
                    || a.Status == ApplicationStatus.Rejected),
                ReachedInterview = g.Count(a =>
                    a.StatusHistory.Any(s => s.ToStatus == ApplicationStatus.Interviewing) || a.Interviews.Any()),
                ReachedOffer = g.Count(a => a.StatusHistory.Any(s => s.ToStatus == ApplicationStatus.Offer)),
                Accepted = g.Count(a => a.Status == ApplicationStatus.Accepted),
            })
            .SingleOrDefaultAsync(cancellationToken);
        var conversion = funnel is null
            ? new ConversionDto(0, 0, 0, 0, 0, null, null, null)
            : new ConversionDto(
                funnel.Applied, funnel.Responded, funnel.ReachedInterview, funnel.ReachedOffer, funnel.Accepted,
                Rate(funnel.Responded, funnel.Applied),
                Rate(funnel.ReachedInterview, funnel.Applied),
                Rate(funnel.ReachedOffer, funnel.Applied));

        // 4. Interview counts, in one aggregate.
        var weekAhead = now.AddDays(7);
        var interviewStats = await (
                from i in db.Interviews.AsNoTracking()
                join a in applications on i.JobApplicationId equals a.Id
                select i)
            .GroupBy(_ => 1)
            .Select(g => new InterviewSummaryDto(
                g.Count(),
                g.Count(i => i.Outcome == InterviewOutcome.Pending),
                g.Count(i => i.Outcome == InterviewOutcome.Passed),
                g.Count(i => i.Outcome == InterviewOutcome.Failed),
                g.Count(i => i.Outcome == InterviewOutcome.Cancelled),
                g.Count(i => i.Outcome == InterviewOutcome.Pending && i.ScheduledAtUtc < now),
                g.Count(i => i.Outcome == InterviewOutcome.Pending && i.ScheduledAtUtc >= now && i.ScheduledAtUtc < weekAhead)))
            .SingleOrDefaultAsync(cancellationToken)
            ?? new InterviewSummaryDto(0, 0, 0, 0, 0, 0, 0);

        // 5. The soonest pending interviews (partial index on pending interviews' scheduled time).
        IReadOnlyList<InterviewListItemDto> nextInterviews = query.NextInterviews == 0
            ? []
            : (await interviewQueries.UpcomingAsync(
                new UpcomingInterviewQuery { Days = 30, PageSize = query.NextInterviews }, cancellationToken)).Items;

        return new DashboardDto(now, totals, byStatus, conversion, interviewStats, appliedByMonth, nextInterviews);
    }

    private static double? Rate(int count, int outOf) =>
        outOf == 0 ? null : Math.Round((double)count / outOf, 4);
}
