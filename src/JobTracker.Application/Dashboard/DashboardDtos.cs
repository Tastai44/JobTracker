using JobTracker.Application.Interviews;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Dashboard;

public sealed record DashboardDto(
    DateTime GeneratedAtUtc,
    ApplicationTotalsDto Totals,
    IReadOnlyList<StatusCountDto> ByStatus,
    ConversionDto Conversion,
    InterviewSummaryDto Interviews,
    IReadOnlyList<MonthlyCountDto> AppliedByMonth,
    IReadOnlyList<InterviewListItemDto> NextInterviews);

/// <param name="AppliedLast7Days">Applied on today or one of the 6 days before (UTC dates).</param>
/// <param name="AppliedLast30Days">Applied on today or one of the 29 days before (UTC dates).</param>
public sealed record ApplicationTotalsDto(int Total, int Open, int Closed, int AppliedLast7Days, int AppliedLast30Days);

/// <summary>One entry per status, in workflow order, including statuses with no applications.</summary>
public sealed record StatusCountDto(ApplicationStatus Status, int Count);

/// <summary>
/// How far applications got, out of those that were ever applied for (wishlist items never applied for are left out).
/// Rates are fractions between 0 and 1, rounded to 4 decimals, and null when nothing has been applied for yet.
/// </summary>
/// <param name="Responded">Moved on from Applied in any way except being withdrawn: interviewing, an offer or a rejection.</param>
/// <param name="ReachedInterview">Ever Interviewing, or has at least one interview.</param>
/// <param name="ReachedOffer">Ever received an offer.</param>
public sealed record ConversionDto(
    int Applied,
    int Responded,
    int ReachedInterview,
    int ReachedOffer,
    int Accepted,
    double? ResponseRate,
    double? InterviewRate,
    double? OfferRate);

/// <param name="Overdue">Still pending, but scheduled in the past: their outcome needs recording.</param>
/// <param name="UpcomingNext7Days">Pending and scheduled from now until 7 days ahead.</param>
public sealed record InterviewSummaryDto(
    int Total,
    int Pending,
    int Passed,
    int Failed,
    int Cancelled,
    int Overdue,
    int UpcomingNext7Days);

public sealed record MonthlyCountDto(int Year, int Month, int Count);

public sealed record DashboardQuery
{
    public const int MaxMonths = 24;
    public const int MaxNextInterviews = 20;

    /// <summary>Months in <see cref="DashboardDto.AppliedByMonth"/>, ending with the current month.</summary>
    public int Months { get; init; } = 6;

    /// <summary>How many of the soonest pending interviews (in the next 30 days) to include.</summary>
    public int NextInterviews { get; init; } = 5;
}
