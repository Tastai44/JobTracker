using JobTracker.Application.Common.Models;
using JobTracker.Application.Companies;
using Microsoft.AspNetCore.Mvc;

namespace JobTracker.API.Controllers;

[ApiController]
[Route("api/companies")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class CompaniesController(ICompanyService companies) : ControllerBase
{
    /// <summary>Lists companies alphabetically, optionally filtered by name.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CompanyDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<CompanyDto>> List([FromQuery] CompanyQuery query, CancellationToken cancellationToken) =>
        companies.ListAsync(query, cancellationToken);

    [HttpGet("{id:guid}", Name = nameof(GetCompany))]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CompanyDto> GetCompany(Guid id, CancellationToken cancellationToken) =>
        companies.GetAsync(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompanyDto>> Create(CreateCompanyRequest request, CancellationToken cancellationToken)
    {
        var company = await companies.CreateAsync(request, cancellationToken);
        return CreatedAtRoute(nameof(GetCompany), new { id = company.Id }, company);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<CompanyDto> Update(Guid id, UpdateCompanyRequest request, CancellationToken cancellationToken) =>
        companies.UpdateAsync(id, request, cancellationToken);

    /// <summary>Deletes a company. Fails with 409 while it still has job applications.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await companies.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
