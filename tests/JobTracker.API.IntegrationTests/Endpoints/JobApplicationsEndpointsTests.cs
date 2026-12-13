using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Companies;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class JobApplicationsEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    // Each test runs as its own newly registered user.
    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<CompanyDto> CreateCompanyAsync(string name = "Canva") =>
        await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique(name)))).ReadAsync<CompanyDto>();

    private async Task<JobApplicationDto> CreateApplicationAsync(CreateJobApplicationRequest request)
    {
        var response = await _client.PostJsonAsync("/api/applications", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<JobApplicationDto>();
    }

    [Fact]
    public async Task Crud_FullLifecycle()
    {
        var company = await CreateCompanyAsync();
        var otherCompany = await CreateCompanyAsync("Atlassian");

        // Create
        var created = await CreateApplicationAsync(new CreateJobApplicationRequest(
            company.Id, "Backend Engineer",
            JobUrl: "https://example.com/jobs/1",
            Location: "Sydney",
            WorkMode: WorkMode.Hybrid,
            EmploymentType: EmploymentType.FullTime,
            Salary: new SalaryDto(100_000, 120_000, "aud"),
            Notes: "Referral"));
        Assert.Equal(company.Id, created.Company.Id);
        Assert.Equal(company.Name, created.Company.Name);
        Assert.Equal(ApplicationStatus.Wishlist, created.Status);
        Assert.Equal(new SalaryDto(100_000, 120_000, "AUD"), created.Salary);
        Assert.Equal([ApplicationStatus.Applied, ApplicationStatus.Withdrawn], created.AllowedNextStatuses);
        Assert.Single(created.StatusHistory);

        // Read
        var fetched = await (await _client.GetAsync($"/api/applications/{created.Id}")).ReadAsync<JobApplicationDto>();
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal("Backend Engineer", fetched.JobTitle);

        // Update (including moving it to another company and clearing the salary)
        var updatedResponse = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateJobApplicationRequest(
            otherCompany.Id, "Senior Backend Engineer", Location: "Remote", WorkMode: WorkMode.Remote,
            EmploymentType: EmploymentType.Contract, Salary: null, Notes: "Updated"));
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        var updated = await updatedResponse.ReadAsync<JobApplicationDto>();
        Assert.Equal(otherCompany.Id, updated.Company.Id);
        Assert.Equal("Senior Backend Engineer", updated.JobTitle);
        Assert.Null(updated.Salary);
        Assert.Null(updated.JobUrl);
        Assert.Equal("Updated", updated.Notes);

        // Delete
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/applications/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/applications/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task Create_WithAppliedOn_StartsAsApplied()
    {
        var company = await CreateCompanyAsync();
        var appliedOn = new DateOnly(2026, 11, 2);

        var created = await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Engineer", AppliedOn: appliedOn));

        Assert.Equal(ApplicationStatus.Applied, created.Status);
        Assert.Equal(appliedOn, created.AppliedOn);
        Assert.Equal(2, created.StatusHistory.Count);
    }

    [Fact]
    public async Task Create_WithInvalidData_Returns400WithFieldErrors()
    {
        var response = await _client.PostJsonAsync("/api/applications", new CreateJobApplicationRequest(
            Guid.Empty, "", JobUrl: "ftp://nope", Salary: new SalaryDto(200, 100, "dollars")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadValidationProblemAsync();
        Assert.Contains("companyId", problem.Errors.Keys);
        Assert.Contains("jobTitle", problem.Errors.Keys);
        Assert.Contains("jobUrl", problem.Errors.Keys);
        Assert.Contains("salary.max", problem.Errors.Keys);
        Assert.Contains("salary.currency", problem.Errors.Keys);
    }

    [Fact]
    public async Task Create_ForUnknownCompany_Returns400()
    {
        var response = await _client.PostJsonAsync("/api/applications", new CreateJobApplicationRequest(Guid.NewGuid(), "Engineer"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("companyId", (await response.ReadValidationProblemAsync()).Errors.Keys);
    }

    [Fact]
    public async Task Create_WithUnknownEnumValue_Returns400()
    {
        var company = await CreateCompanyAsync();

        var response = await _client.PostJsonAsync("/api/applications",
            new { companyId = company.Id, jobTitle = "Engineer", workMode = "Underwater" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChangeStatus_FollowsWorkflow_AndRejectsInvalidTransitions()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Engineer"));

        var applied = await _client.PostJsonAsync($"/api/applications/{application.Id}/status",
            new ChangeStatusRequest(ApplicationStatus.Applied, "Submitted online", new DateOnly(2026, 11, 2)));
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        var afterApply = await applied.ReadAsync<JobApplicationDto>();
        Assert.Equal(ApplicationStatus.Applied, afterApply.Status);
        Assert.Equal(new DateOnly(2026, 11, 2), afterApply.AppliedOn);

        var invalid = await _client.PostJsonAsync($"/api/applications/{application.Id}/status",
            new ChangeStatusRequest(ApplicationStatus.Accepted));
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        Assert.Contains("Cannot change status from Applied to Accepted", (await invalid.ReadProblemAsync()).Detail);

        var rejected = await (await _client.PostJsonAsync($"/api/applications/{application.Id}/status",
            new ChangeStatusRequest(ApplicationStatus.Rejected, "Not progressing"))).ReadAsync<JobApplicationDto>();
        Assert.True(rejected.IsClosed);
        Assert.NotNull(rejected.ClosedAtUtc);
        Assert.Empty(rejected.AllowedNextStatuses);
        Assert.Equal("Not progressing", rejected.StatusHistory[^1].Note);
    }

    [Fact]
    public async Task ClosedApplication_RejectsUpdate_ButAllowsNotes()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Engineer"));
        await _client.PostJsonAsync($"/api/applications/{application.Id}/status", new ChangeStatusRequest(ApplicationStatus.Withdrawn));

        var update = await _client.PutJsonAsync($"/api/applications/{application.Id}",
            new UpdateJobApplicationRequest(company.Id, "Changed"));
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);

        var notes = await _client.PutJsonAsync($"/api/applications/{application.Id}/notes",
            new UpdateNotesRequest("Withdrew after accepting another offer."));
        Assert.Equal(HttpStatusCode.OK, notes.StatusCode);
        Assert.Equal("Withdrew after accepting another offer.", (await notes.ReadAsync<JobApplicationDto>()).Notes);
    }

    [Fact]
    public async Task List_FiltersByCompanyStatusAndSearch()
    {
        var company = await CreateCompanyAsync("Filterco");
        await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Frontend Developer"));
        await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Backend Developer", AppliedOn: new DateOnly(2026, 11, 1)));
        await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Data Analyst", AppliedOn: new DateOnly(2026, 11, 3)));

        var all = await (await _client.GetAsync($"/api/applications?companyId={company.Id}")).ReadAsync<PagedResult<JobApplicationSummaryDto>>();
        Assert.Equal(3, all.TotalCount);
        Assert.All(all.Items, i => Assert.Equal(company.Name, i.Company.Name));

        var applied = await (await _client.GetAsync($"/api/applications?companyId={company.Id}&status=Applied&sort=AppliedOn&descending=false"))
            .ReadAsync<PagedResult<JobApplicationSummaryDto>>();
        Assert.Equal(["Backend Developer", "Data Analyst"], applied.Items.Select(i => i.JobTitle));

        var search = await (await _client.GetAsync($"/api/applications?companyId={company.Id}&search=developer"))
            .ReadAsync<PagedResult<JobApplicationSummaryDto>>();
        Assert.Equal(2, search.TotalCount);

        var paged = await (await _client.GetAsync($"/api/applications?companyId={company.Id}&pageSize=2&page=2"))
            .ReadAsync<PagedResult<JobApplicationSummaryDto>>();
        Assert.Single(paged.Items);
        Assert.Equal(2, paged.TotalPages);
        Assert.False(paged.HasNextPage);
    }

    [Fact]
    public async Task List_SearchMatchesCompanyName()
    {
        var company = await CreateCompanyAsync("Searchable");
        await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Engineer"));

        var result = await (await _client.GetAsync($"/api/applications?search={Uri.EscapeDataString(company.Name.ToLowerInvariant())}"))
            .ReadAsync<PagedResult<JobApplicationSummaryDto>>();

        Assert.Equal(company.Id, Assert.Single(result.Items).Company.Id);
    }

    [Fact]
    public async Task Delete_UnknownId_Returns404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/applications/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task StatusHistory_RecordsEveryTransitionInOrder_AndNotRejectedOnes()
    {
        var company = await CreateCompanyAsync();
        var application = await CreateApplicationAsync(new CreateJobApplicationRequest(company.Id, "Engineer"));
        var statusUrl = $"/api/applications/{application.Id}/status";

        await _client.PostJsonAsync(statusUrl, new ChangeStatusRequest(ApplicationStatus.Applied, "Submitted"));
        await _client.PostJsonAsync(statusUrl, new ChangeStatusRequest(ApplicationStatus.Offer));
        var sameStatus = await _client.PostJsonAsync(statusUrl, new ChangeStatusRequest(ApplicationStatus.Offer));
        var backwards = await _client.PostJsonAsync(statusUrl, new ChangeStatusRequest(ApplicationStatus.Applied));
        await _client.PostJsonAsync(statusUrl, new ChangeStatusRequest(ApplicationStatus.Accepted, "Signed"));

        Assert.Equal(HttpStatusCode.Conflict, sameStatus.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, backwards.StatusCode);
        Assert.Contains("Allowed: Accepted, Declined, Rejected", (await backwards.ReadProblemAsync()).Detail);

        var response = await _client.GetAsync($"/api/applications/{application.Id}/status-history");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var history = await response.ReadAsync<List<StatusChangeDto>>();

        Assert.Equal(
            [(null, ApplicationStatus.Wishlist), (ApplicationStatus.Wishlist, ApplicationStatus.Applied),
             (ApplicationStatus.Applied, ApplicationStatus.Offer), (ApplicationStatus.Offer, ApplicationStatus.Accepted)],
            history.Select(h => ((ApplicationStatus?)h.FromStatus, h.ToStatus)));
        Assert.Equal("Submitted", history[1].Note);
        Assert.Equal("Signed", history[3].Note);
        Assert.True(history.Zip(history.Skip(1)).All(p => p.First.ChangedAtUtc <= p.Second.ChangedAtUtc));

        var closed = await _client.PostJsonAsync(statusUrl, new ChangeStatusRequest(ApplicationStatus.Withdrawn));
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Contains("none, the application is closed", (await closed.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task StatusHistory_UnknownApplication_Returns404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/applications/{Guid.NewGuid()}/status-history")).StatusCode);
    }
}
