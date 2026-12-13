using JobTracker.Application.Dashboard;
using Microsoft.AspNetCore.Mvc;

namespace JobTracker.API.Controllers;

[ApiController]
[Route("api/dashboard")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    /// <summary>
    /// Statistics for the caller's applications: totals, counts per status, conversion rates, interview counts,
    /// applications per month (<c>months</c>, default 6) and the next pending interviews (<c>nextInterviews</c>, default 5).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<DashboardDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<DashboardDto> Get([FromQuery] DashboardQuery query, CancellationToken cancellationToken) =>
        dashboard.GetAsync(query, cancellationToken);
}
