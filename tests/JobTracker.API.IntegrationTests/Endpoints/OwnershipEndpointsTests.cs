using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Companies;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Notes;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>Two users share the API; neither can see or change the other's data, and ids don't leak across.</summary>
[Collection(PostgresCollection.Name)]
public class OwnershipEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private CompanyDto _aliceCompany = null!;
    private JobApplicationDto _aliceApplication = null!;

    public async Task InitializeAsync()
    {
        _alice = await factory.CreateAuthenticatedClientAsync();
        _bob = await factory.CreateAuthenticatedClientAsync();

        _aliceCompany = await (await _alice.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Atlassian"))))
            .ReadAsync<CompanyDto>();
        var created = await _alice.PostJsonAsync("/api/applications", new CreateJobApplicationRequest(_aliceCompany.Id, "Engineer"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        _aliceApplication = await created.ReadAsync<JobApplicationDto>();
    }

    public Task DisposeAsync()
    {
        _alice.Dispose();
        _bob.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Lists_OnlyContainTheCallersData()
    {
        var bobCompanies = await (await _bob.GetAsync("/api/companies?pageSize=100")).ReadAsync<PagedResult<CompanyDto>>();
        var bobApplications = await (await _bob.GetAsync("/api/applications?pageSize=100")).ReadAsync<PagedResult<JobApplicationSummaryDto>>();
        var aliceCompanies = await (await _alice.GetAsync("/api/companies?pageSize=100")).ReadAsync<PagedResult<CompanyDto>>();
        var aliceApplications = await (await _alice.GetAsync("/api/applications?pageSize=100")).ReadAsync<PagedResult<JobApplicationSummaryDto>>();

        Assert.Empty(bobCompanies.Items);
        Assert.Equal(0, bobCompanies.TotalCount);
        Assert.Empty(bobApplications.Items);
        Assert.Equal(0, bobApplications.TotalCount);
        Assert.Equal(_aliceCompany.Id, Assert.Single(aliceCompanies.Items).Id);
        Assert.Equal(_aliceApplication.Id, Assert.Single(aliceApplications.Items).Id);
    }

    [Fact]
    public async Task Lists_FilteredByAnotherUsersCompany_AreEmpty()
    {
        var page = await (await _bob.GetAsync($"/api/applications?companyId={_aliceCompany.Id}"))
            .ReadAsync<PagedResult<JobApplicationSummaryDto>>();

        Assert.Empty(page.Items);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task AnotherUsersCompany_Returns404(string method)
    {
        var url = $"/api/companies/{_aliceCompany.Id}";
        var response = method switch
        {
            "GET" => await _bob.GetAsync(url),
            "PUT" => await _bob.PutJsonAsync(url, new UpdateCompanyRequest("Hijacked")),
            _ => await _bob.DeleteAsync(url),
        };

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var unchanged = await (await _alice.GetAsync(url)).ReadAsync<CompanyDto>();
        Assert.Equal(_aliceCompany.Name, unchanged.Name);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("PUT", "")]
    [InlineData("PUT", "/notes")]
    [InlineData("POST", "/status")]
    [InlineData("DELETE", "")]
    public async Task AnotherUsersApplication_Returns404(string method, string suffix)
    {
        var url = $"/api/applications/{_aliceApplication.Id}{suffix}";
        var response = (method, suffix) switch
        {
            ("GET", _) => await _bob.GetAsync(url),
            ("PUT", "") => await _bob.PutJsonAsync(url, new UpdateJobApplicationRequest(_aliceCompany.Id, "Hijacked")),
            ("PUT", _) => await _bob.PutJsonAsync(url, new UpdateNotesRequest("Hijacked")),
            ("POST", _) => await _bob.PostJsonAsync(url, new ChangeStatusRequest(ApplicationStatus.Withdrawn)),
            _ => await _bob.DeleteAsync(url),
        };

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var unchanged = await (await _alice.GetAsync($"/api/applications/{_aliceApplication.Id}")).ReadAsync<JobApplicationDto>();
        Assert.Equal("Engineer", unchanged.JobTitle);
        Assert.Null(unchanged.Notes);
        Assert.Equal(ApplicationStatus.Wishlist, unchanged.Status);
    }

    [Fact]
    public async Task CreatingAnApplication_ForAnotherUsersCompany_Returns400()
    {
        var response = await _bob.PostJsonAsync("/api/applications", new CreateJobApplicationRequest(_aliceCompany.Id, "Engineer"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("companyId", (await response.ReadValidationProblemAsync()).Errors.Keys);
    }

    [Fact]
    public async Task MovingAnApplication_ToAnotherUsersCompany_Returns400()
    {
        var bobCompany = await (await _bob.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Canva")))).ReadAsync<CompanyDto>();
        var bobApplication = await (await _bob.PostJsonAsync("/api/applications", new CreateJobApplicationRequest(bobCompany.Id, "Engineer")))
            .ReadAsync<JobApplicationDto>();

        var response = await _bob.PutJsonAsync($"/api/applications/{bobApplication.Id}",
            new UpdateJobApplicationRequest(_aliceCompany.Id, "Engineer"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CompanyNames_AreUniquePerUserOnly()
    {
        var response = await _bob.PostJsonAsync("/api/companies", new CreateCompanyRequest(_aliceCompany.Name));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task ApplicationCount_OnlyCountsTheOwnersApplications()
    {
        var bobCompany = await (await _bob.PostJsonAsync("/api/companies", new CreateCompanyRequest(_aliceCompany.Name))).ReadAsync<CompanyDto>();

        Assert.Equal(0, bobCompany.ApplicationCount);
        Assert.Equal(1, (await (await _alice.GetAsync($"/api/companies/{_aliceCompany.Id}")).ReadAsync<CompanyDto>()).ApplicationCount);
    }

    [Fact]
    public async Task InterviewsNotesAndHistory_OfAnotherUsersApplication_Return404()
    {
        var id = _aliceApplication.Id;
        await _alice.PostJsonAsync($"/api/applications/{id}/status", new ChangeStatusRequest(ApplicationStatus.Applied));
        var interview = await (await _alice.PostJsonAsync($"/api/applications/{id}/interviews",
            new ScheduleInterviewRequest(InterviewType.Video, DateTime.UtcNow.AddDays(3)))).ReadAsync<InterviewDto>();
        var note = await (await _alice.PostJsonAsync($"/api/applications/{id}/notes", new ApplicationNoteRequest("Private")))
            .ReadAsync<ApplicationNoteDto>();

        Assert.Equal(HttpStatusCode.NotFound, (await _bob.GetAsync($"/api/applications/{id}/status-history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bob.GetAsync($"/api/applications/{id}/interviews")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bob.GetAsync($"/api/applications/{id}/notes")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bob.PostJsonAsync($"/api/applications/{id}/interviews",
            new ScheduleInterviewRequest(InterviewType.Video, DateTime.UtcNow.AddDays(4)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bob.PostJsonAsync($"/api/applications/{id}/interviews/{interview.Id}/outcome",
            new RecordInterviewOutcomeRequest(InterviewOutcome.Failed))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bob.PostJsonAsync($"/api/applications/{id}/notes", new ApplicationNoteRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bob.DeleteAsync($"/api/applications/{id}/notes/{note.Id}")).StatusCode);

        // Alice's data is untouched.
        Assert.Equal(InterviewOutcome.Pending,
            (await (await _alice.GetAsync($"/api/applications/{id}/interviews/{interview.Id}")).ReadAsync<InterviewDto>()).Outcome);
        Assert.Single(await (await _alice.GetAsync($"/api/applications/{id}/notes")).ReadAsync<List<ApplicationNoteDto>>());
    }
}
