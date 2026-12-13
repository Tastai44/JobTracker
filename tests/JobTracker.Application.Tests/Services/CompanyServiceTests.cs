using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Companies;
using JobTracker.Application.Tests.Support;

namespace JobTracker.Application.Tests.Services;

public class CompanyServiceTests : ServiceTestBase
{
    [Fact]
    public async Task Create_TrimsAndReturnsTheStoredCompany()
    {
        var company = await Companies().CreateAsync(
            new CreateCompanyRequest("  Canva ", "https://canva.com", "Design", "Sydney"));

        Assert.Equal("Canva", company.Name);
        Assert.Equal(0, company.ApplicationCount);
        Assert.Equal(company, await Companies().GetAsync(company.Id));
    }

    [Fact]
    public async Task Create_WithInvalidRequest_ThrowsValidationException_AndSavesNothing()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Companies().CreateAsync(new CreateCompanyRequest("")));

        Assert.Equal(0, (await Companies().ListAsync(new CompanyQuery())).TotalCount);
    }

    [Fact]
    public async Task Create_WhenAnonymous_ThrowsUnauthorized()
    {
        CurrentUserId = null;

        await Assert.ThrowsAsync<UnauthorizedException>(() => Companies().CreateAsync(new CreateCompanyRequest("Canva")));
    }

    [Fact]
    public async Task Create_DuplicateNameIgnoringCase_ThrowsConflict()
    {
        await CreateCompanyAsync("Canva");

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Companies().CreateAsync(new CreateCompanyRequest(" CANVA ")));
        Assert.Contains("already exists", ex.Message);
    }

    [Fact]
    public async Task Create_SameNameAsAnotherUsersCompany_IsAllowed()
    {
        await CreateCompanyAsync("Canva");
        CurrentUserId = Guid.NewGuid();

        var company = await CreateCompanyAsync("Canva");

        Assert.Equal("Canva", company.Name);
    }

    [Fact]
    public async Task Update_ToItsOwnNameInDifferentCase_IsAllowed_ButNotToAnotherCompanysName()
    {
        var canva = await CreateCompanyAsync("Canva");
        await CreateCompanyAsync("Atlassian");

        var renamed = await Companies().UpdateAsync(canva.Id, new UpdateCompanyRequest("CANVA"));
        Assert.Equal("CANVA", renamed.Name);

        await Assert.ThrowsAsync<ConflictException>(() => Companies().UpdateAsync(canva.Id, new UpdateCompanyRequest("atlassian")));
    }

    [Fact]
    public async Task Delete_WithApplications_ThrowsConflict_AndKeepsTheCompany()
    {
        var company = await CreateCompanyAsync();
        await CreateApplicationAsync(company.Id);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Companies().DeleteAsync(company.Id));

        Assert.Contains("1 job application", ex.Message);
        Assert.Equal(1, (await Companies().GetAsync(company.Id)).ApplicationCount);
    }

    [Fact]
    public async Task Delete_RemovesTheCompany()
    {
        var company = await CreateCompanyAsync();

        await Companies().DeleteAsync(company.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => Companies().GetAsync(company.Id));
    }

    [Fact]
    public async Task AnotherUsersCompany_IsNotFound_ForEveryOperation()
    {
        var company = await CreateCompanyAsync();
        CurrentUserId = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() => Companies().GetAsync(company.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => Companies().UpdateAsync(company.Id, new UpdateCompanyRequest("Mine")));
        await Assert.ThrowsAsync<NotFoundException>(() => Companies().DeleteAsync(company.Id));
        Assert.Empty((await Companies().ListAsync(new CompanyQuery())).Items);
    }

    [Fact]
    public async Task List_SearchesFiltersSortsAndPages()
    {
        var alpha = await CreateCompanyAsync("Alpha_Labs", "Software");
        var beta = await CreateCompanyAsync("Beta Labs", "Retail");
        var gamma = await CreateCompanyAsync("Gamma", "FinTech Software");
        await CreateApplicationAsync(gamma.Id);
        await CreateApplicationAsync(gamma.Id);
        await CreateApplicationAsync(beta.Id);

        var labs = await Companies().ListAsync(new CompanyQuery { Search = "labs" });
        Assert.Equal([alpha.Id, beta.Id], labs.Items.Select(c => c.Id));

        var literalUnderscore = await Companies().ListAsync(new CompanyQuery { Search = "a_l" });
        Assert.Equal(alpha.Id, Assert.Single(literalUnderscore.Items).Id);

        var software = await Companies().ListAsync(new CompanyQuery { Industry = "SOFTWARE" });
        Assert.Equal([alpha.Id, gamma.Id], software.Items.Select(c => c.Id));

        var byCount = await Companies().ListAsync(new CompanyQuery { Sort = CompanySort.ApplicationCount, Descending = true });
        Assert.Equal([gamma.Id, beta.Id, alpha.Id], byCount.Items.Select(c => c.Id));
        Assert.Equal([2, 1, 0], byCount.Items.Select(c => c.ApplicationCount));

        var page2 = await Companies().ListAsync(new CompanyQuery { PageSize = 2, Page = 2 });
        Assert.Equal(gamma.Id, Assert.Single(page2.Items).Id);
        Assert.Equal(3, page2.TotalCount);
        Assert.True(page2.HasPreviousPage);
        Assert.False(page2.HasNextPage);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task List_WithInvalidPaging_ThrowsValidationException(int page, int pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            Companies().ListAsync(new CompanyQuery { Page = page, PageSize = pageSize }));
    }
}
