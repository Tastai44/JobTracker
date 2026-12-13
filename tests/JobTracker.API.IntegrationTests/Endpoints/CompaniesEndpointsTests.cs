using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Companies;
using JobTracker.Application.JobApplications;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

[Collection(PostgresCollection.Name)]
public class CompaniesEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    // Each test runs as its own newly registered user.
    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Crud_FullLifecycle()
    {
        var name = Unique("Atlassian");

        // Create
        var created = await _client.PostJsonAsync("/api/companies",
            new CreateCompanyRequest($"  {name} ", "https://atlassian.com", "Software", "Sydney"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var company = await created.ReadAsync<CompanyDto>();
        Assert.Equal(name, company.Name);
        Assert.Equal(0, company.ApplicationCount);
        Assert.Equal($"/api/companies/{company.Id}", created.Headers.Location!.AbsolutePath);

        // Read
        var fetched = await (await _client.GetAsync($"/api/companies/{company.Id}")).ReadAsync<CompanyDto>();
        Assert.Equal(company, fetched);

        // Update
        var renamed = Unique("Atlassian Pty Ltd");
        var updatedResponse = await _client.PutJsonAsync($"/api/companies/{company.Id}",
            new UpdateCompanyRequest(renamed, null, "Software", "Remote", "Great culture"));
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        var updated = await updatedResponse.ReadAsync<CompanyDto>();
        Assert.Equal(renamed, updated.Name);
        Assert.Null(updated.Website);
        Assert.NotNull(updated.UpdatedAtUtc);

        // Delete
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/companies/{company.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/companies/{company.Id}")).StatusCode);
    }

    [Fact]
    public async Task List_FiltersByNameCaseInsensitively()
    {
        var marker = Guid.NewGuid().ToString("N")[..8];
        await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest($"Canva {marker}"));
        await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest($"Google {marker}"));

        var page = await (await _client.GetAsync($"/api/companies?search=CANVA%20{marker}")).ReadAsync<PagedResult<CompanyDto>>();

        var company = Assert.Single(page.Items);
        Assert.Equal($"Canva {marker}", company.Name);
        Assert.Equal(1, page.TotalCount);
    }

    [Fact]
    public async Task Create_WithInvalidData_Returns400WithFieldErrors()
    {
        var response = await _client.PostJsonAsync("/api/companies",
            new CreateCompanyRequest("", Website: "not-a-url", Industry: new string('x', 101)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadValidationProblemAsync();
        Assert.Contains("name", problem.Errors.Keys);
        Assert.Contains("website", problem.Errors.Keys);
        Assert.Contains("industry", problem.Errors.Keys);
    }

    [Fact]
    public async Task Create_WithDuplicateName_Returns409()
    {
        var name = Unique("Canva");
        await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(name));

        var response = await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(name.ToUpperInvariant()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_ToAnotherCompanysName_Returns409()
    {
        var first = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("First")))).ReadAsync<CompanyDto>();
        var second = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Second")))).ReadAsync<CompanyDto>();

        var response = await _client.PutJsonAsync($"/api/companies/{second.Id}", new UpdateCompanyRequest(first.Name));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Delete_WithApplications_Returns409()
    {
        var company = await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Busy")))).ReadAsync<CompanyDto>();
        await _client.PostJsonAsync("/api/applications", new CreateJobApplicationRequest(company.Id, "Engineer"));

        var response = await _client.DeleteAsync($"/api/companies/{company.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var refreshed = await (await _client.GetAsync($"/api/companies/{company.Id}")).ReadAsync<CompanyDto>();
        Assert.Equal(1, refreshed.ApplicationCount);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task UnknownId_Returns404ProblemDetails(string method)
    {
        var url = $"/api/companies/{Guid.NewGuid()}";
        var response = method switch
        {
            "GET" => await _client.GetAsync(url),
            "PUT" => await _client.PutJsonAsync(url, new UpdateCompanyRequest("Anything")),
            _ => await _client.DeleteAsync(url),
        };

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task List_WithInvalidPaging_Returns400()
    {
        var response = await _client.GetAsync("/api/companies?page=0&pageSize=500");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadValidationProblemAsync();
        Assert.Contains("page", problem.Errors.Keys);
        Assert.Contains("pageSize", problem.Errors.Keys);
    }
}
