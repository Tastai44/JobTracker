using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Companies;
using JobTracker.Application.Dashboard;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class DashboardEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private HttpClient _client = null!;
    private CompanyDto _company = null!;

    public async Task InitializeAsync()
    {
        _client = await factory.CreateAuthenticatedClientAsync();
        _company = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Canva"))))
            .ReadAsync<CompanyDto>();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<Guid> CreateAsync(string title, DateOnly? appliedOn = null) =>
        (await (await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(_company.Id, title, AppliedOn: appliedOn))).ReadAsync<JobApplicationDto>()).Id;

    private async Task ChangeStatusAsync(Guid id, ApplicationStatus status) =>
        Assert.Equal(HttpStatusCode.OK,
            (await _client.PostJsonAsync($"/api/applications/{id}/status", new ChangeStatusRequest(status))).StatusCode);

    private async Task<InterviewDto> ScheduleAsync(Guid id, DateTime at) =>
        await (await _client.PostJsonAsync($"/api/applications/{id}/interviews",
            new ScheduleInterviewRequest(InterviewType.Video, at))).ReadAsync<InterviewDto>();

    [Fact]
    public async Task NewUser_HasAnEmptyDashboard()
    {
        var dashboard = await (await _client.GetAsync("/api/dashboard")).ReadAsync<DashboardDto>();

        Assert.Equal(new ApplicationTotalsDto(0, 0, 0, 0, 0), dashboard.Totals);
        Assert.Equal(Enum.GetValues<ApplicationStatus>(), dashboard.ByStatus.Select(s => s.Status));
        Assert.All(dashboard.ByStatus, s => Assert.Equal(0, s.Count));
        Assert.Equal(new ConversionDto(0, 0, 0, 0, 0, null, null, null), dashboard.Conversion);
        Assert.Equal(new InterviewSummaryDto(0, 0, 0, 0, 0, 0, 0), dashboard.Interviews);
        Assert.Equal(6, dashboard.AppliedByMonth.Count);
        Assert.All(dashboard.AppliedByMonth, m => Assert.Equal(0, m.Count));
        Assert.Empty(dashboard.NextInterviews);
    }

    [Fact]
    public async Task Dashboard_AggregatesTheUsersApplicationsAndInterviews()
    {
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        DateOnly DaysAgo(int days) => today.AddDays(-days);

        await CreateAsync("Wishlist only");
        await CreateAsync("Applied today", DaysAgo(0));

        var interviewing = await CreateAsync("Interviewing", DaysAgo(10));
        var passed = await ScheduleAsync(interviewing, now.AddDays(-3)); // moves it to Interviewing
        await _client.PostJsonAsync($"/api/applications/{interviewing}/interviews/{passed.Id}/outcome",
            new RecordInterviewOutcomeRequest(InterviewOutcome.Passed));
        await ScheduleAsync(interviewing, now.AddDays(-2));            // pending, overdue
        var next = await ScheduleAsync(interviewing, now.AddDays(1));  // pending, upcoming

        var accepted = await CreateAsync("Accepted", DaysAgo(40));
        await ChangeStatusAsync(accepted, ApplicationStatus.Offer);
        await ChangeStatusAsync(accepted, ApplicationStatus.Accepted);

        var rejected = await CreateAsync("Rejected", DaysAgo(5));
        await ChangeStatusAsync(rejected, ApplicationStatus.Rejected);

        var withdrawn = await CreateAsync("Withdrawn before applying");
        await ChangeStatusAsync(withdrawn, ApplicationStatus.Withdrawn);

        var response = await _client.GetAsync("/api/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dashboard = await response.ReadAsync<DashboardDto>();

        Assert.Equal(new ApplicationTotalsDto(Total: 6, Open: 3, Closed: 3, AppliedLast7Days: 2, AppliedLast30Days: 3),
            dashboard.Totals);
        Assert.Equal([1, 1, 1, 0, 1, 0, 1, 1], dashboard.ByStatus.Select(s => s.Count));

        // 4 applied; responded: interviewing, accepted (via offer), rejected; withdrawn-before-applying is left out.
        Assert.Equal(new ConversionDto(4, 3, 1, 1, 1, 0.75, 0.25, 0.25), dashboard.Conversion);

        Assert.Equal(new InterviewSummaryDto(Total: 3, Pending: 2, Passed: 1, Failed: 0, Cancelled: 0, Overdue: 1, UpcomingNext7Days: 1),
            dashboard.Interviews);

        var expectedMonths = Enumerable.Range(0, 6)
            .Select(i => new DateOnly(today.Year, today.Month, 1).AddMonths(i - 5))
            .Select(m => new MonthlyCountDto(m.Year, m.Month,
                new[] { DaysAgo(0), DaysAgo(10), DaysAgo(40), DaysAgo(5) }.Count(d => d.Year == m.Year && d.Month == m.Month)))
            .ToList();
        Assert.Equal(expectedMonths, dashboard.AppliedByMonth);

        var upcoming = Assert.Single(dashboard.NextInterviews);
        Assert.Equal(next.Id, upcoming.Id);
        Assert.Equal(interviewing, upcoming.ApplicationId);
        Assert.Equal(_company.Name, upcoming.Company.Name);
    }

    [Fact]
    public async Task Dashboard_OnlyCountsTheCallersData()
    {
        await CreateAsync("Mine", DateOnly.FromDateTime(DateTime.UtcNow));
        using var other = await factory.CreateAuthenticatedClientAsync();

        var theirs = await (await other.GetAsync("/api/dashboard")).ReadAsync<DashboardDto>();
        var mine = await (await _client.GetAsync("/api/dashboard")).ReadAsync<DashboardDto>();

        Assert.Equal(0, theirs.Totals.Total);
        Assert.Equal(1, mine.Totals.Total);
    }

    [Fact]
    public async Task Dashboard_HonoursMonthsAndNextInterviews()
    {
        var dashboard = await (await _client.GetAsync("/api/dashboard?months=12&nextInterviews=0")).ReadAsync<DashboardDto>();

        Assert.Equal(12, dashboard.AppliedByMonth.Count);
        var current = dashboard.AppliedByMonth[^1];
        Assert.Equal((DateTime.UtcNow.Year, DateTime.UtcNow.Month), (current.Year, current.Month));
    }

    [Theory]
    [InlineData("months=0")]
    [InlineData("months=25")]
    [InlineData("nextInterviews=21")]
    public async Task Dashboard_InvalidOptions_Return400(string query)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/api/dashboard?{query}")).StatusCode);
    }
}
