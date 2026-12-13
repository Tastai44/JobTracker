using System.Net;
using System.Text;
using System.Text.Json;
using JobTracker.API.IntegrationTests.Infrastructure;
using JobTracker.Application.Companies;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Enums;
using static JobTracker.API.IntegrationTests.Infrastructure.ApiJson;

namespace JobTracker.API.IntegrationTests.Endpoints;

/// <summary>
/// The error contract: every error is RFC 7807 problem details (<c>application/problem+json</c>) with a status that
/// matches the response, a title, a trace id for support, and never exception details.
/// </summary>
[Collection(PostgresCollection.Name)]
public class ErrorResponseTests(PostgresApiFactory factory) : IAsyncLifetime
{
    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.CreateAuthenticatedClientAsync();

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Checks the shared problem details shape and returns the body for further checks.</summary>
    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {(int)expected}, got {(int)response.StatusCode}: {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = JsonDocument.Parse(body).RootElement;
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("   at ", body);           // no stack trace
        Assert.DoesNotContain("Exception", body);         // no exception type names
        return problem;
    }

    private static string[] ErrorKeys(JsonElement problem) =>
        problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray();

    private Task<HttpResponseMessage> PostRawAsync(string url, string body, string contentType = "application/json") =>
        _client.PostAsync(url, new StringContent(body, Encoding.UTF8, contentType));

    private async Task<Guid> CreateCompanyAsync() =>
        (await (await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(Unique("Canva")))).ReadAsync<CompanyDto>()).Id;

    [Fact]
    public async Task ValidationFailure_Returns400_WithCamelCaseFieldErrors()
    {
        var response = await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest("", Website: "notaurl"));

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("One or more validation errors occurred.", problem.GetProperty("title").GetString());
        Assert.Equal(["name", "website"], ErrorKeys(problem).Order());
        Assert.All(problem.GetProperty("errors").EnumerateObject(), e => Assert.True(e.Value.GetArrayLength() > 0));
    }

    [Fact]
    public async Task NestedValidationFailure_UsesDottedPath()
    {
        var response = await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(await CreateCompanyAsync(), "Engineer", Salary: new SalaryDto(-1, null, "AUD")));

        Assert.Contains("salary.min", ErrorKeys(await AssertProblemAsync(response, HttpStatusCode.BadRequest)));
    }

    [Theory]
    [InlineData("{ \"name\": ")]           // truncated
    [InlineData("not json")]
    [InlineData("[]")]                      // wrong JSON shape
    public async Task MalformedJson_Returns400(string body)
    {
        var problem = await AssertProblemAsync(await PostRawAsync("/api/companies", body), HttpStatusCode.BadRequest);

        Assert.NotEmpty(ErrorKeys(problem));
    }

    [Fact]
    public async Task EmptyBody_Returns400()
    {
        await AssertProblemAsync(await PostRawAsync("/api/companies", ""), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UnknownEnumValue_Returns400()
    {
        var response = await PostRawAsync("/api/applications",
            $$"""{ "companyId": "{{await CreateCompanyAsync()}}", "jobTitle": "Engineer", "workMode": "Underwater" }""");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task InvalidQueryParameter_Returns400()
    {
        var problem = await AssertProblemAsync(await _client.GetAsync("/api/applications?pageSize=1000"), HttpStatusCode.BadRequest);

        Assert.Contains("pageSize", ErrorKeys(problem));
    }

    [Fact]
    public async Task MissingToken_Returns401()
    {
        using var anonymous = factory.CreateClient();

        await AssertProblemAsync(await anonymous.GetAsync("/api/applications"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UnknownId_Returns404_NamingTheResource()
    {
        var id = Guid.NewGuid();

        var problem = await AssertProblemAsync(await _client.GetAsync($"/api/applications/{id}"), HttpStatusCode.NotFound);

        Assert.Equal($"JobApplication '{id}' was not found.", problem.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("/api/nothing-here")]
    [InlineData("/api/applications/not-a-guid")] // fails the {id:guid} route constraint
    public async Task UnknownRoute_Returns404(string url)
    {
        await AssertProblemAsync(await _client.GetAsync(url), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WrongMethod_Returns405()
    {
        var response = await _client.DeleteAsync("/api/applications");

        await AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed);
        Assert.Contains("GET", response.Content.Headers.Allow);
        Assert.Contains("POST", response.Content.Headers.Allow);
    }

    [Fact]
    public async Task Conflict_Returns409()
    {
        var name = Unique("Duplicate");
        await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(name));

        var problem = await AssertProblemAsync(
            await _client.PostJsonAsync("/api/companies", new CreateCompanyRequest(name)), HttpStatusCode.Conflict);

        Assert.Contains("already exists", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task BusinessConflict_Returns409()
    {
        var application = await (await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(await CreateCompanyAsync(), "Engineer"))).ReadAsync<JobApplicationDto>();

        var response = await _client.PostJsonAsync($"/api/applications/{application.Id}/status",
            new ChangeStatusRequest(ApplicationStatus.Accepted));

        var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("Business rule conflict.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task UnsupportedContentType_Returns415()
    {
        await AssertProblemAsync(await PostRawAsync("/api/companies", "name=Canva", "text/plain"), HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task DomainRuleViolation_Returns422()
    {
        var application = await (await _client.PostJsonAsync("/api/applications",
            new CreateJobApplicationRequest(await CreateCompanyAsync(), "Engineer", AppliedOn: new DateOnly(2026, 11, 2))))
            .ReadAsync<JobApplicationDto>();

        var response = await _client.PostJsonAsync($"/api/applications/{application.Id}/interviews",
            new ScheduleInterviewRequest(InterviewType.Video, new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)));

        var problem = await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("Business rule violated.", problem.GetProperty("title").GetString());
    }
}
