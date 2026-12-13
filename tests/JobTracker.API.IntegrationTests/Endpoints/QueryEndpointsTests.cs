using System.Net;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Companies;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>Filtering, search, sorting and paging of the application and company lists.</summary>
[Collection(PostgresCollection.Name)]
public class QueryEndpointsTests(PostgresApiFactory factory) : IAsyncLifetime
{
    // Each test runs as a new user, so lists contain only what the test created.
    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    private async Task<CompanyDto> CreateCompanyAsync(string name, string? industry = null) =>
        await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(name, Industry: industry))).ReadAsync<CompanyDto>();

    private async Task<JobApplicationDto> CreateAsync(CreateJobApplicationRequest request)
    {
        var response = await _client.PostJsonAsync("/api/applications", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<JobApplicationDto>();
    }

    private async Task<PagedResult<T>> GetAsync<T>(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<PagedResult<T>>();
    }

    private Task<PagedResult<JobApplicationSummaryDto>> ApplicationsAsync(string query) =>
        GetAsync<JobApplicationSummaryDto>($"/api/applications?{query}");

    [Fact]
    public async Task Applications_FilterByStatusesWorkModeEmploymentTypeAndAppliedRange()
    {
        var company = await CreateCompanyAsync("Canva");
        await CreateAsync(new(company.Id, "Wishlist remote", WorkMode: WorkMode.Remote));
        var nov1 = await CreateAsync(new(company.Id, "Applied Nov 1", WorkMode: WorkMode.Hybrid,
            EmploymentType: EmploymentType.FullTime, AppliedOn: new DateOnly(2026, 11, 1)));
        var nov15 = await CreateAsync(new(company.Id, "Applied Nov 15", WorkMode: WorkMode.Remote,
            EmploymentType: EmploymentType.Contract, AppliedOn: new DateOnly(2026, 11, 15)));
        var dec1 = await CreateAsync(new(company.Id, "Applied Dec 1", WorkMode: WorkMode.Remote,
            EmploymentType: EmploymentType.Contract, AppliedOn: new DateOnly(2026, 12, 1)));
        await _client.PostJsonAsync($"/api/applications/{dec1.Id}/status", new ChangeStatusRequest(ApplicationStatus.Offer));

        var statuses = await ApplicationsAsync("status=Applied&status=Offer&sort=AppliedOn&descending=false");
        Assert.Equal([nov1.Id, nov15.Id, dec1.Id], statuses.Items.Select(i => i.Id));

        var remote = await ApplicationsAsync("workMode=Remote");
        Assert.Equal(3, remote.TotalCount);

        var remoteContract = await ApplicationsAsync("workMode=Remote&employmentType=Contract&sort=AppliedOn&descending=false");
        Assert.Equal([nov15.Id, dec1.Id], remoteContract.Items.Select(i => i.Id));

        var november = await ApplicationsAsync("appliedFrom=2026-11-01&appliedTo=2026-11-30&sort=AppliedOn&descending=false");
        Assert.Equal([nov1.Id, nov15.Id], november.Items.Select(i => i.Id));

        var since = await ApplicationsAsync("appliedFrom=2026-11-10");
        Assert.Equal(2, since.TotalCount); // the wishlist item has no applied date and is excluded
    }

    [Fact]
    public async Task Applications_Search_TreatsWildcardsLiterally()
    {
        var company = await CreateCompanyAsync(Unique("Acme"));
        await CreateAsync(new(company.Id, "100% Remote Engineer"));
        await CreateAsync(new(company.Id, "Remote Engineer 100"));
        await CreateAsync(new(company.Id, "Data_Engineer"));
        await CreateAsync(new(company.Id, "DataXEngineer"));

        Assert.Equal(["100% Remote Engineer"], (await ApplicationsAsync("search=100%25")).Items.Select(i => i.JobTitle));
        Assert.Equal(["Data_Engineer"], (await ApplicationsAsync("search=a_e")).Items.Select(i => i.JobTitle));
        Assert.Equal(4, (await ApplicationsAsync("search=ENGINEER")).TotalCount);
        Assert.Equal(0, (await ApplicationsAsync("search=%25%25")).TotalCount);
    }

    [Theory]
    [InlineData("CreatedAt", false)]
    [InlineData("CreatedAt", true)]
    [InlineData("Recent", true)]
    [InlineData("JobTitle", false)]
    [InlineData("Company", false)]
    [InlineData("AppliedOn", true)]
    public async Task Applications_EverySort_PagesWithoutGapsOrRepeats(string sort, bool descending)
    {
        var company = await CreateCompanyAsync("Same company");
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
            ids.Add((await CreateAsync(new(company.Id, "Same title"))).Id); // ties on every sort key but the id

        var seen = new List<Guid>();
        for (var page = 1; page <= 3; page++)
            seen.AddRange((await ApplicationsAsync($"sort={sort}&descending={descending}&pageSize=2&page={page}")).Items.Select(i => i.Id));

        Assert.Equal(ids.Order(), seen.Order());
    }

    [Fact]
    public async Task Applications_SortByCreatedAt()
    {
        var company = await CreateCompanyAsync("Canva");
        var first = await CreateAsync(new(company.Id, "B"));
        var second = await CreateAsync(new(company.Id, "A"));
        await _client.PutJsonAsync($"/api/applications/{first.Id}/notes", new UpdateNotesRequest("touch")); // first is now most recent

        Assert.Equal([first.Id, second.Id], (await ApplicationsAsync("sort=CreatedAt&descending=false")).Items.Select(i => i.Id));
        Assert.Equal([first.Id, second.Id], (await ApplicationsAsync("sort=Recent")).Items.Select(i => i.Id));
        Assert.Equal([second.Id, first.Id], (await ApplicationsAsync("sort=CreatedAt&descending=true")).Items.Select(i => i.Id));
    }

    [Theory]
    [InlineData("appliedFrom=2026-12-01&appliedTo=2026-11-01")]
    [InlineData("workMode=Underwater")]
    [InlineData("status=Applied&status=Nope")]
    [InlineData("sort=Salary")]
    public async Task Applications_InvalidQuery_Returns400(string query)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/api/applications?{query}")).StatusCode);
    }

    [Fact]
    public async Task Companies_SortByApplicationCountAndFilterByIndustry()
    {
        var one = await CreateCompanyAsync("Alpha", "Software");
        var three = await CreateAsync3(await CreateCompanyAsync("Bravo", "FinTech Software"));
        var none = await CreateCompanyAsync("Charlie", "Retail");
        await CreateAsync(new(one.Id, "Engineer"));

        var byCount = await GetAsync<CompanyDto>("/api/companies?sort=ApplicationCount&descending=true");
        Assert.Equal([three.Id, one.Id, none.Id], byCount.Items.Select(c => c.Id));
        Assert.Equal([3, 1, 0], byCount.Items.Select(c => c.ApplicationCount));

        var software = await GetAsync<CompanyDto>("/api/companies?industry=software");
        Assert.Equal([one.Id, three.Id], software.Items.Select(c => c.Id));

        var byNameDesc = await GetAsync<CompanyDto>("/api/companies?descending=true");
        Assert.Equal([none.Id, three.Id, one.Id], byNameDesc.Items.Select(c => c.Id));

        async Task<CompanyDto> CreateAsync3(CompanyDto company)
        {
            for (var i = 0; i < 3; i++)
                await CreateAsync(new(company.Id, $"Role {i}"));
            return company;
        }
    }

    [Fact]
    public async Task Companies_Search_TreatsWildcardsLiterally()
    {
        await CreateCompanyAsync("AT&T_Labs");
        await CreateCompanyAsync("ATXT Labs");

        var result = await GetAsync<CompanyDto>("/api/companies?search=t_l");

        Assert.Equal(["AT&T_Labs"], result.Items.Select(c => c.Name));
    }
}
