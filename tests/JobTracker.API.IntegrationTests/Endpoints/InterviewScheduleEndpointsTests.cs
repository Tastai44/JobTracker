using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Companies;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>Interviews across all applications: <c>/api/interviews</c> and <c>/api/interviews/upcoming</c>.</summary>
[Collection(PostgresCollection.Name)]
public class InterviewScheduleEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private HttpClient _client = null!;
    private DateTime _now;
    private CompanyDto _canva = null!;
    private CompanyDto _atlassian = null!;
    private Guid _canvaApp;
    private Guid _atlassianApp;
    private InterviewDto _past = null!;     // Canva, 3 days ago, Passed
    private InterviewDto _tomorrow = null!; // Canva, in 1 day, pending, Technical
    private InterviewDto _in5Days = null!;  // Atlassian, in 5 days, pending
    private InterviewDto _in20Days = null!; // Atlassian, in 20 days, pending

    public async Task InitializeAsync()
    {
        _client = await factory.CreateAuthenticatedClientAsync();
        _now = DateTime.UtcNow;
        var appliedOn = DateOnly.FromDateTime(_now.AddDays(-10));

        (_canva, _canvaApp) = await CreateApplicationAsync("Canva", appliedOn);
        (_atlassian, _atlassianApp) = await CreateApplicationAsync("Atlassian", appliedOn);

        _past = await ScheduleAsync(_canvaApp, InterviewType.PhoneScreen, _now.AddDays(-3));
        await _client.PostJsonAsync($"/api/applications/{_canvaApp}/interviews/{_past.Id}/outcome",
            new RecordInterviewOutcomeRequest(InterviewOutcome.Passed));
        _tomorrow = await ScheduleAsync(_canvaApp, InterviewType.Technical, _now.AddDays(1));
        _in5Days = await ScheduleAsync(_atlassianApp, InterviewType.Video, _now.AddDays(5));
        _in20Days = await ScheduleAsync(_atlassianApp, InterviewType.Final, _now.AddDays(20));
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(CompanyDto, Guid)> CreateApplicationAsync(string companyName, DateOnly appliedOn)
    {
        var company = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique(companyName))))
            .ReadAsync<CompanyDto>();
        var application = await (await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(company.Id, "Engineer", AppliedOn: appliedOn))).ReadAsync<JobApplicationDto>();
        return (company, application.Id);
    }

    private async Task<InterviewDto> ScheduleAsync(Guid applicationId, InterviewType type, DateTime at)
    {
        var response = await _client.PostJsonAsync($"/api/applications/{applicationId}/interviews", new ScheduleInterviewRequest(type, at));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<InterviewDto>();
    }

    private async Task<PagedResult<InterviewListItemDto>> GetAsync(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<PagedResult<InterviewListItemDto>>();
    }

    private static string Iso(DateTime value) => Uri.EscapeDataString(value.ToString("O"));

    [Fact]
    public async Task List_ReturnsAllInterviewsWithApplicationAndCompany_EarliestFirst()
    {
        var page = await GetAsync("/api/interviews");

        Assert.Equal([_past.Id, _tomorrow.Id, _in5Days.Id, _in20Days.Id], page.Items.Select(i => i.Id));
        var item = page.Items[1];
        Assert.Equal(_canvaApp, item.ApplicationId);
        Assert.Equal(_canva.Name, item.Company.Name);
        Assert.Equal("Engineer", item.JobTitle);
        Assert.Equal(ApplicationStatus.Interviewing, item.ApplicationStatus);
        Assert.Equal(InterviewType.Technical, item.Type);
    }

    [Fact]
    public async Task List_FiltersByTimeRangeOutcomeTypeAndCompany()
    {
        var range = await GetAsync($"/api/interviews?from={Iso(_now)}&to={Iso(_now.AddDays(10))}");
        Assert.Equal([_tomorrow.Id, _in5Days.Id], range.Items.Select(i => i.Id));

        var passed = await GetAsync("/api/interviews?outcome=Passed");
        Assert.Equal(_past.Id, Assert.Single(passed.Items).Id);

        var types = await GetAsync("/api/interviews?type=Technical&type=Final");
        Assert.Equal([_tomorrow.Id, _in20Days.Id], types.Items.Select(i => i.Id));

        var atlassian = await GetAsync($"/api/interviews?companyId={_atlassian.Id}&descending=true");
        Assert.Equal([_in20Days.Id, _in5Days.Id], atlassian.Items.Select(i => i.Id));

        var application = await GetAsync($"/api/interviews?applicationId={_canvaApp}");
        Assert.Equal(2, application.TotalCount);
    }

    [Fact]
    public async Task List_Pages()
    {
        var first = await GetAsync("/api/interviews?pageSize=3");
        var second = await GetAsync("/api/interviews?pageSize=3&page=2");

        Assert.Equal(4, first.TotalCount);
        Assert.True(first.HasNextPage);
        Assert.Equal(_in20Days.Id, Assert.Single(second.Items).Id);
    }

    [Fact]
    public async Task Upcoming_OnlyPendingWithinTheWindow()
    {
        var week = await GetAsync("/api/interviews/upcoming?days=7");
        Assert.Equal([_tomorrow.Id, _in5Days.Id], week.Items.Select(i => i.Id));

        var defaultWindow = await GetAsync("/api/interviews/upcoming");
        Assert.Equal(2, defaultWindow.TotalCount); // 14 days

        var month = await GetAsync("/api/interviews/upcoming?days=30");
        Assert.Equal([_tomorrow.Id, _in5Days.Id, _in20Days.Id], month.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task Upcoming_ExcludesInterviewsOfClosedApplications()
    {
        await _client.PostJsonAsync($"/api/applications/{_atlassianApp}/status", new ChangeStatusRequest(ApplicationStatus.Rejected));

        var month = await GetAsync("/api/interviews/upcoming?days=30");

        Assert.Equal(_tomorrow.Id, Assert.Single(month.Items).Id);
    }

    [Fact]
    public async Task OtherUsers_SeeNoneOfTheseInterviews()
    {
        using var other = await factory.CreateAuthenticatedClientAsync();

        var all = await (await other.GetAsync("/api/interviews")).ReadAsync<PagedResult<InterviewListItemDto>>();
        var byApplication = await (await other.GetAsync($"/api/interviews?applicationId={_canvaApp}")).ReadAsync<PagedResult<InterviewListItemDto>>();
        var upcoming = await (await other.GetAsync("/api/interviews/upcoming?days=30")).ReadAsync<PagedResult<InterviewListItemDto>>();

        Assert.Equal(0, all.TotalCount);
        Assert.Equal(0, byApplication.TotalCount);
        Assert.Equal(0, upcoming.TotalCount);
    }

    [Theory]
    [InlineData("/api/interviews/upcoming?days=0")]
    [InlineData("/api/interviews/upcoming?days=366")]
    [InlineData("/api/interviews?outcome=Maybe")]
    [InlineData("/api/interviews?from=2026-12-10T00:00:00Z&to=2026-12-01T00:00:00Z")]
    [InlineData("/api/interviews?pageSize=101")]
    public async Task InvalidQueries_Return400(string url)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(url)).StatusCode);
    }
}
