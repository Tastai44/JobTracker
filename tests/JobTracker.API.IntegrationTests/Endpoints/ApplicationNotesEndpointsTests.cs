using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Companies;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Notes;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class ApplicationNotesEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private HttpClient _client = null!;
    private JobApplicationDto _application = null!;
    private string NotesUrl => $"/api/applications/{_application.Id}/notes";

    public async Task InitializeAsync()
    {
        _client = await factory.CreateAuthenticatedClientAsync();
        var company = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Canva"))))
            .ReadAsync<CompanyDto>();
        _application = await (await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(company.Id, "Engineer"))).ReadAsync<JobApplicationDto>();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<ApplicationNoteDto> AddAsync(string content)
    {
        var response = await _client.PostJsonAsync(NotesUrl, new ApplicationNoteRequest(content));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<ApplicationNoteDto>();
    }

    [Fact]
    public async Task Note_FullLifecycle()
    {
        var first = await AddAsync("  Recruiter reached out on LinkedIn  ");
        Assert.Equal("Recruiter reached out on LinkedIn", first.Content);
        Assert.Null(first.UpdatedAtUtc);
        var second = await AddAsync("Sent a thank-you email");

        // Newest first.
        var list = await (await _client.GetAsync(NotesUrl)).ReadAsync<List<ApplicationNoteDto>>();
        Assert.Equal([second.Id, first.Id], list.Select(n => n.Id));

        var updated = await _client.PutJsonAsync($"{NotesUrl}/{first.Id}", new ApplicationNoteRequest("Recruiter: Sam"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var afterUpdate = await updated.ReadAsync<ApplicationNoteDto>();
        Assert.Equal("Recruiter: Sam", afterUpdate.Content);
        Assert.NotNull(afterUpdate.UpdatedAtUtc);
        Assert.Equal(first.CreatedAtUtc, afterUpdate.CreatedAtUtc);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{NotesUrl}/{first.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{NotesUrl}/{first.Id}")).StatusCode);
        Assert.Equal(second.Id, Assert.Single(await (await _client.GetAsync(NotesUrl)).ReadAsync<List<ApplicationNoteDto>>()).Id);
    }

    [Fact]
    public async Task Notes_CanBeManagedOnClosedApplications()
    {
        await _client.PostJsonAsync($"/api/applications/{_application.Id}/status", new ChangeStatusRequest(ApplicationStatus.Withdrawn));

        var note = await AddAsync("Withdrew: role was relocated.");
        var edit = await _client.PutJsonAsync($"{NotesUrl}/{note.Id}", new ApplicationNoteRequest("Withdrew: role moved to Melbourne."));

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Add_Blank_Returns400(string content)
    {
        var response = await _client.PostJsonAsync(NotesUrl, new ApplicationNoteRequest(content));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("content", (await response.ReadValidationProblemAsync()).Errors.Keys);
    }

    [Fact]
    public async Task Add_TooLong_Returns400()
    {
        var response = await _client.PostJsonAsync(NotesUrl, new ApplicationNoteRequest(new string('x', 4001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UnknownApplicationOrNote_Returns404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/applications/{Guid.NewGuid()}/notes")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _client.PostJsonAsync($"/api/applications/{Guid.NewGuid()}/notes", new ApplicationNoteRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _client.PutJsonAsync($"{NotesUrl}/{Guid.NewGuid()}", new ApplicationNoteRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"{NotesUrl}/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task SummaryNotesField_IsSeparateFromTheLog()
    {
        await AddAsync("Log entry");

        var summary = await _client.PutJsonAsync($"/api/applications/{_application.Id}/notes", new UpdateNotesRequest("Summary"));

        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        Assert.Equal("Summary", (await summary.ReadAsync<JobApplicationDto>()).Notes);
        Assert.Single(await (await _client.GetAsync(NotesUrl)).ReadAsync<List<ApplicationNoteDto>>());
    }
}
