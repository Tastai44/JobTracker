using JobTracker.Application.Common.Models;
using JobTracker.Application.JobApplications;
using Microsoft.AspNetCore.Mvc;

namespace JobTracker.API.Controllers;

[ApiController]
[Route("api/applications")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class JobApplicationsController(IJobApplicationService applications) : ControllerBase
{
    /// <summary>Lists applications with filtering, sorting and paging.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<JobApplicationSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<JobApplicationSummaryDto>> List(
        [FromQuery] JobApplicationQuery query, CancellationToken cancellationToken) =>
        applications.ListAsync(query, cancellationToken);

    /// <summary>Gets an application with its interviews and status history.</summary>
    [HttpGet("{id:guid}", Name = nameof(GetApplication))]
    [ProducesResponseType<JobApplicationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<JobApplicationDto> GetApplication(Guid id, CancellationToken cancellationToken) =>
        applications.GetAsync(id, cancellationToken);

    /// <summary>Creates an application in Wishlist, or in Applied when <c>appliedOn</c> is given.</summary>
    [HttpPost]
    [ProducesResponseType<JobApplicationDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<JobApplicationDto>> Create(
        CreateJobApplicationRequest request, CancellationToken cancellationToken)
    {
        var application = await applications.CreateAsync(request, cancellationToken);
        return CreatedAtRoute(nameof(GetApplication), new { id = application.Id }, application);
    }

    /// <summary>Replaces the details, salary and notes of an open application.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<JobApplicationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<JobApplicationDto> Update(
        Guid id, UpdateJobApplicationRequest request, CancellationToken cancellationToken) =>
        applications.UpdateAsync(id, request, cancellationToken);

    /// <summary>Sets the free-text notes field only. Allowed on closed applications too. For timestamped notes see <c>/notes</c> (GET, POST).</summary>
    [HttpPut("{id:guid}/notes")]
    [ProducesResponseType<JobApplicationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<JobApplicationDto> UpdateNotes(
        Guid id, UpdateNotesRequest request, CancellationToken cancellationToken) =>
        applications.UpdateNotesAsync(id, request, cancellationToken);

    /// <summary>
    /// Moves the application to a new status, following the allowed workflow, and records it in the status history.
    /// 409 when the transition is not allowed from the current status, or another request changed the application first.
    /// </summary>
    [HttpPost("{id:guid}/status")]
    [ProducesResponseType<JobApplicationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<JobApplicationDto> ChangeStatus(
        Guid id, ChangeStatusRequest request, CancellationToken cancellationToken) =>
        applications.ChangeStatusAsync(id, request, cancellationToken);

    /// <summary>Every status the application has been in, oldest first. The first entry has no <c>fromStatus</c>.</summary>
    [HttpGet("{id:guid}/status-history")]
    [ProducesResponseType<IReadOnlyList<StatusChangeDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<StatusChangeDto>> GetStatusHistory(Guid id, CancellationToken cancellationToken) =>
        applications.GetStatusHistoryAsync(id, cancellationToken);

    /// <summary>Deletes an application with its interviews and status history.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await applications.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
