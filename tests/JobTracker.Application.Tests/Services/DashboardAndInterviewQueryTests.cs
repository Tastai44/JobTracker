using FluentValidation;
using JobTracker.Application.Dashboard;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Tests.Support;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Tests.Services;

/// <summary>Reporting services, with the clock fixed at <see cref="ServiceTestBase.Now"/> (2026-11-20 02:00 UTC).</summary>
public class DashboardAndInterviewQueryTests : ServiceTestBase
{
    private async Task<Guid> AppliedAsync(Guid companyId, DateOnly appliedOn, string title = "Engineer") =>
        (await CreateApplicationAsync(companyId, title, appliedOn)).Id;

    private async Task<InterviewDto> ScheduleAsync(Guid applicationId, DateTime at, InterviewType type = InterviewType.Video) =>
        await Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(type, at));

    [Fact]
    public async Task Dashboard_EmptyForNewUser()
    {
        var dashboard = await Dashboard().GetAsync(new DashboardQuery());

        Assert.Equal(Now.UtcDateTime, dashboard.GeneratedAtUtc);
        Assert.Equal(new ApplicationTotalsDto(0, 0, 0, 0, 0), dashboard.Totals);
        Assert.Equal(new ConversionDto(0, 0, 0, 0, 0, null, null, null), dashboard.Conversion);
        Assert.Equal(
            [(2026, 6), (2026, 7), (2026, 8), (2026, 9), (2026, 10), (2026, 11)],
            dashboard.AppliedByMonth.Select(m => (m.Year, m.Month)));
    }

    [Fact]
    public async Task Dashboard_CountsWindowsAndMonthBoundaries()
    {
        var company = (await CreateCompanyAsync()).Id;
        await AppliedAsync(company, Today);                   // 2026-11-20: last 7 and 30 days
        await AppliedAsync(company, Today.AddDays(-6));       // 2026-11-14: edge of last 7 days
        await AppliedAsync(company, Today.AddDays(-7));       // 2026-11-13: outside 7, inside 30
        await AppliedAsync(company, Today.AddDays(-29));      // 2026-10-22: edge of last 30 days
        await AppliedAsync(company, Today.AddDays(-30));      // 2026-10-21: outside 30
        await AppliedAsync(company, new DateOnly(2026, 6, 1)); // first day of the 6-month window
        await AppliedAsync(company, new DateOnly(2026, 5, 31)); // just before it
        await CreateApplicationAsync(company);                // wishlist, never applied

        var dashboard = await Dashboard().GetAsync(new DashboardQuery());

        Assert.Equal(new ApplicationTotalsDto(8, 8, 0, AppliedLast7Days: 2, AppliedLast30Days: 4), dashboard.Totals);
        Assert.Equal([1, 0, 0, 0, 2, 3], dashboard.AppliedByMonth.Select(m => m.Count)); // Jun..Nov
        Assert.Equal(7, dashboard.Conversion.Applied);
    }

    [Fact]
    public async Task Dashboard_ConversionAndInterviewSummary()
    {
        var company = (await CreateCompanyAsync()).Id;
        var now = Now.UtcDateTime;

        var interviewing = await AppliedAsync(company, Today.AddDays(-10));
        var passed = await ScheduleAsync(interviewing, now.AddDays(-2));
        await Interviews().RecordOutcomeAsync(interviewing, passed.Id, new(InterviewOutcome.Passed));
        await ScheduleAsync(interviewing, now.AddHours(-1));   // pending, overdue
        await ScheduleAsync(interviewing, now.AddDays(6));     // pending, within 7 days
        await ScheduleAsync(interviewing, now.AddDays(8));     // pending, beyond 7 days

        // Interviewed, then rejected: the cancelled interview still counts as reaching interview.
        var rejectedAfterInterview = await AppliedAsync(company, Today.AddDays(-9));
        await ScheduleAsync(rejectedAfterInterview, now.AddDays(2));
        await Applications().ChangeStatusAsync(rejectedAfterInterview, new ChangeStatusRequest(ApplicationStatus.Rejected));

        var offer = await AppliedAsync(company, Today.AddDays(-8));
        await Applications().ChangeStatusAsync(offer, new ChangeStatusRequest(ApplicationStatus.Offer));
        await Applications().ChangeStatusAsync(offer, new ChangeStatusRequest(ApplicationStatus.Declined));

        await AppliedAsync(company, Today.AddDays(-1));         // no response yet
        var withdrawn = await AppliedAsync(company, Today.AddDays(-1));
        await Applications().ChangeStatusAsync(withdrawn, new ChangeStatusRequest(ApplicationStatus.Withdrawn)); // not a response

        var dashboard = await Dashboard().GetAsync(new DashboardQuery());

        Assert.Equal(new ConversionDto(Applied: 5, Responded: 3, ReachedInterview: 2, ReachedOffer: 1, Accepted: 0,
            ResponseRate: 0.6, InterviewRate: 0.4, OfferRate: 0.2), dashboard.Conversion);
        Assert.Equal(new InterviewSummaryDto(Total: 5, Pending: 3, Passed: 1, Failed: 0, Cancelled: 1, Overdue: 1, UpcomingNext7Days: 1),
            dashboard.Interviews);
        Assert.Equal(
            [ApplicationStatus.Wishlist, ApplicationStatus.Applied, ApplicationStatus.Interviewing, ApplicationStatus.Offer,
             ApplicationStatus.Accepted, ApplicationStatus.Declined, ApplicationStatus.Rejected, ApplicationStatus.Withdrawn],
            dashboard.ByStatus.Select(s => s.Status));
        Assert.Equal([0, 1, 1, 0, 0, 1, 1, 1], dashboard.ByStatus.Select(s => s.Count));
        Assert.Equal([now.AddDays(6), now.AddDays(8)], dashboard.NextInterviews.Select(i => i.ScheduledAtUtc));
    }

    [Fact]
    public async Task Dashboard_RoundsRatesToFourDecimals()
    {
        var company = (await CreateCompanyAsync()).Id;
        for (var i = 0; i < 3; i++)
            await AppliedAsync(company, Today, $"Role {i}");
        var offer = await AppliedAsync(company, Today, "Offer");
        await Applications().ChangeStatusAsync(offer, new ChangeStatusRequest(ApplicationStatus.Offer));
        // 1 of 4 is 0.25 exactly; add two more so it's 1 of 6.
        await AppliedAsync(company, Today, "Role 3");
        await AppliedAsync(company, Today, "Role 4");

        var conversion = (await Dashboard().GetAsync(new DashboardQuery())).Conversion;

        Assert.Equal(0.1667, conversion.OfferRate);
    }

    [Fact]
    public async Task Upcoming_UsesTheClock_AndOnlyPendingInterviewsInTheWindow()
    {
        var company = (await CreateCompanyAsync()).Id;
        var application = await AppliedAsync(company, Today.AddDays(-10));
        var now = Now.UtcDateTime;
        await ScheduleAsync(application, now.AddMinutes(-1));            // just past
        var soon = await ScheduleAsync(application, now.AddMinutes(1));
        var edge = await ScheduleAsync(application, now.AddDays(3).AddMinutes(-1));
        await ScheduleAsync(application, now.AddDays(3));                // window end is exclusive
        var done = await ScheduleAsync(application, now.AddDays(1));
        await Interviews().RecordOutcomeAsync(application, done.Id, new(InterviewOutcome.Cancelled));

        var upcoming = await InterviewQueries().UpcomingAsync(new UpcomingInterviewQuery { Days = 3 });

        Assert.Equal([soon.Id, edge.Id], upcoming.Items.Select(i => i.Id));

        Clock.Advance(TimeSpan.FromDays(1));
        var dayLater = await InterviewQueries().UpcomingAsync(new UpcomingInterviewQuery { Days = 3 });
        Assert.Equal(2, dayLater.TotalCount); // "soon" has passed; the interview at +3 days is now inside
    }

    [Fact]
    public async Task InterviewList_FiltersAndIsScopedToTheUser()
    {
        var canva = (await CreateCompanyAsync("Canva")).Id;
        var atlassian = (await CreateCompanyAsync("Atlassian")).Id;
        var a1 = await AppliedAsync(canva, Today.AddDays(-10));
        var a2 = await AppliedAsync(atlassian, Today.AddDays(-10));
        var now = Now.UtcDateTime;
        var phone = await ScheduleAsync(a1, now.AddDays(1), InterviewType.PhoneScreen);
        var final = await ScheduleAsync(a2, now.AddDays(2), InterviewType.Final);

        var byCompany = await InterviewQueries().ListAsync(new InterviewQuery { CompanyId = atlassian });
        Assert.Equal(final.Id, Assert.Single(byCompany.Items).Id);
        Assert.Equal("Atlassian", byCompany.Items[0].Company.Name);

        var byType = await InterviewQueries().ListAsync(new InterviewQuery { Type = [InterviewType.PhoneScreen] });
        Assert.Equal(phone.Id, Assert.Single(byType.Items).Id);

        var byRange = await InterviewQueries().ListAsync(new InterviewQuery { From = now.AddDays(1.5), To = now.AddDays(3) });
        Assert.Equal(final.Id, Assert.Single(byRange.Items).Id);

        CurrentUserId = Guid.NewGuid();
        Assert.Equal(0, (await InterviewQueries().ListAsync(new InterviewQuery())).TotalCount);
        Assert.Equal(0, (await Dashboard().GetAsync(new DashboardQuery())).Interviews.Total);
    }

    [Fact]
    public async Task InvalidQueries_ThrowValidationException()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Dashboard().GetAsync(new DashboardQuery { Months = 0 }));
        await Assert.ThrowsAsync<ValidationException>(() => InterviewQueries().UpcomingAsync(new UpcomingInterviewQuery { Days = 400 }));
        await Assert.ThrowsAsync<ValidationException>(() =>
            InterviewQueries().ListAsync(new InterviewQuery { From = Now.UtcDateTime, To = Now.UtcDateTime }));
    }
}
