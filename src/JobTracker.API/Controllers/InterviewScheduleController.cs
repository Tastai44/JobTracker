using JobTracker.Application.Common.Models;
using JobTracker.Application.Interviews;
using Microsoft.AspNetCore.Mvc;

namespace JobTracker.API.Controllers;

/// <summary>Interviews across all of the caller's applications. Manage them under <c>/api/applications/{id}/interviews</c>.</summary>
[ApiController]
[Route("api/interviews")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class InterviewScheduleController(IInterviewQueryService interviews) : ControllerBase
{
    /// <summary>
    /// Lists interviews, filtered by time range (<c>from</c> inclusive, <c>to</c> exclusive, UTC), outcome, type,
    /// application or company; sorted by scheduled time and paged.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<InterviewListItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<InterviewListItemDto>> List([FromQuery] InterviewQuery query, CancellationToken cancellationToken) =>
        interviews.ListAsync(query, cancellationToken);

    /// <summary>Pending interviews from now until <c>days</c> ahead (default 14, max 365), earliest first.</summary>
    [HttpGet("upcoming")]
    [ProducesResponseType<PagedResult<InterviewListItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<InterviewListItemDto>> Upcoming(
        [FromQuery] UpcomingInterviewQuery query, CancellationToken cancellationToken) =>
        interviews.UpcomingAsync(query, cancellationToken);
}
