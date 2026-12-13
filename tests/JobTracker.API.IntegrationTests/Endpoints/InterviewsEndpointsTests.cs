using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Companies;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class InterviewsEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private static readonly DateOnly AppliedOn = new(2026, 11, 2);
    private static readonly DateTime FirstAt = new(2026, 11, 10, 1, 0, 0, DateTimeKind.Utc);

    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<JobApplicationDto> CreateApplicationAsync(DateOnly? appliedOn)
    {
        var company = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Canva"))))
            .ReadAsync<CompanyDto>();
        var response = await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(company.Id, "Engineer", AppliedOn: appliedOn));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<JobApplicationDto>();
    }

    private Task<HttpResponseMessage> ScheduleAsync(Guid applicationId, ScheduleInterviewRequest request) =>
        _client.PostJsonAsync($"/api/applications/{applicationId}/interviews", request);

    private async Task<JobApplicationDto> GetApplicationAsync(Guid id) =>
        await (await _client.GetAsync($"/api/applications/{id}")).ReadAsync<JobApplicationDto>();

    [Fact]
    public async Task Interview_FullLifecycle()
    {
        var application = await CreateApplicationAsync(AppliedOn);
        var url = $"/api/applications/{application.Id}/interviews";

        // Schedule: 201 with a location, and the application moves to Interviewing.
        var created = await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.PhoneScreen, FirstAt, "Zoom", "Recruiter call"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var interview = await created.ReadAsync<InterviewDto>();
        Assert.EndsWith($"{url}/{interview.Id}", created.Headers.Location!.ToString());
        Assert.Equal(InterviewOutcome.Pending, interview.Outcome);

        var afterSchedule = await GetApplicationAsync(application.Id);
        Assert.Equal(ApplicationStatus.Interviewing, afterSchedule.Status);
        Assert.Equal("First interview scheduled.", afterSchedule.StatusHistory[^1].Note);

        // Second interview, then list (ordered by time).
        var technical = await (await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.Technical, FirstAt.AddDays(7)))).ReadAsync<InterviewDto>();
        var list = await (await _client.GetAsync(url)).ReadAsync<List<InterviewDto>>();
        Assert.Equal([interview.Id, technical.Id], list.Select(i => i.Id));

        // Update.
        var updated = await _client.PutJsonAsync($"{url}/{interview.Id}",
            new UpdateInterviewRequest(InterviewType.Video, FirstAt.AddHours(2), "Teams", "Moved"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var afterUpdate = await updated.ReadAsync<InterviewDto>();
        Assert.Equal(InterviewType.Video, afterUpdate.Type);
        Assert.Equal(FirstAt.AddHours(2), afterUpdate.ScheduledAtUtc);
        Assert.Equal("Teams", afterUpdate.Location);

        // Outcome, once.
        var outcome = await _client.PostJsonAsync($"{url}/{interview.Id}/outcome",
            new RecordInterviewOutcomeRequest(InterviewOutcome.Passed, "Moving to technical"));
        Assert.Equal(HttpStatusCode.OK, outcome.StatusCode);
        Assert.Equal(InterviewOutcome.Passed, (await outcome.ReadAsync<InterviewDto>()).Outcome);

        var again = await _client.PostJsonAsync($"{url}/{interview.Id}/outcome",
            new RecordInterviewOutcomeRequest(InterviewOutcome.Failed));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // A finished interview can't be edited.
        var editFinished = await _client.PutJsonAsync($"{url}/{interview.Id}",
            new UpdateInterviewRequest(InterviewType.Video, FirstAt, null, null));
        Assert.Equal(HttpStatusCode.Conflict, editFinished.StatusCode);

        // Delete.
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{url}/{technical.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{url}/{technical.Id}")).StatusCode);
        Assert.Single(await (await _client.GetAsync(url)).ReadAsync<List<InterviewDto>>());
    }

    [Fact]
    public async Task Schedule_OnWishlistApplication_Returns409()
    {
        var application = await CreateApplicationAsync(appliedOn: null);

        var response = await ScheduleAsync(application.Id, new ScheduleInterviewRequest(InterviewType.Video, FirstAt));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Applied or Interviewing", (await response.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Schedule_AtSameTimeAsPendingInterview_Returns409()
    {
        var application = await CreateApplicationAsync(AppliedOn);
        await ScheduleAsync(application.Id, new ScheduleInterviewRequest(InterviewType.PhoneScreen, FirstAt));

        // Same instant, sent with an offset.
        var clash = await _client.PostJsonAsync($"/api/applications/{application.Id}/interviews",
            new { type = "Video", scheduledAtUtc = "2026-11-10T12:00:00+11:00" });

        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Contains("already scheduled", (await clash.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Schedule_BeforeAppliedDate_Returns422()
    {
        var application = await CreateApplicationAsync(AppliedOn);

        var response = await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.Video, new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Schedule_WithInvalidData_Returns400()
    {
        var application = await CreateApplicationAsync(AppliedOn);

        var response = await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.Video, default, new string('x', 301)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadValidationProblemAsync();
        Assert.Contains("scheduledAtUtc", problem.Errors.Keys);
        Assert.Contains("location", problem.Errors.Keys);
    }

    [Fact]
    public async Task RecordOutcome_Pending_Returns400()
    {
        var application = await CreateApplicationAsync(AppliedOn);
        var interview = await (await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.Video, FirstAt))).ReadAsync<InterviewDto>();

        var response = await _client.PostJsonAsync($"/api/applications/{application.Id}/interviews/{interview.Id}/outcome",
            new RecordInterviewOutcomeRequest(InterviewOutcome.Pending));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("outcome", (await response.ReadValidationProblemAsync()).Errors.Keys);
    }

    [Fact]
    public async Task ClosingApplication_CancelsPendingInterviews_AndBlocksChanges()
    {
        var application = await CreateApplicationAsync(AppliedOn);
        var interview = await (await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.Video, FirstAt))).ReadAsync<InterviewDto>();

        await _client.PostJsonAsync($"/api/applications/{application.Id}/status",
            new ChangeStatusRequest(ApplicationStatus.Withdrawn, "Took another offer"));

        var url = $"/api/applications/{application.Id}/interviews/{interview.Id}";
        Assert.Equal(InterviewOutcome.Cancelled, (await (await _client.GetAsync(url)).ReadAsync<InterviewDto>()).Outcome);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ScheduleAsync(application.Id,
            new ScheduleInterviewRequest(InterviewType.Video, FirstAt.AddDays(1)))).StatusCode);
    }

    [Fact]
    public async Task UnknownApplicationOrInterview_Returns404()
    {
        var application = await CreateApplicationAsync(AppliedOn);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/applications/{Guid.NewGuid()}/interviews")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/applications/{application.Id}/interviews/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutJsonAsync($"/api/applications/{application.Id}/interviews/{Guid.NewGuid()}",
            new UpdateInterviewRequest(InterviewType.Video, FirstAt))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/applications/{application.Id}/interviews/{Guid.NewGuid()}")).StatusCode);
    }
}
