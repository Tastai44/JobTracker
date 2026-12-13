using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using Microsoft.AspNetCore.Mvc;

namespace JobTracker.API.Controllers;

/// <summary>Interviews of a job application.</summary>
[ApiController]
[Route("api/applications/{applicationId:guid}/interviews")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class InterviewsController(IInterviewService interviews) : ControllerBase
{
    /// <summary>Lists the application's interviews, earliest first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<InterviewDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<InterviewDto>> List(Guid applicationId, CancellationToken cancellationToken) =>
        interviews.ListAsync(applicationId, cancellationToken);

    [HttpGet("{interviewId:guid}", Name = nameof(GetInterview))]
    [ProducesResponseType<InterviewDto>(StatusCodes.Status200OK)]
    public Task<InterviewDto> GetInterview(Guid applicationId, Guid interviewId, CancellationToken cancellationToken) =>
        interviews.GetAsync(applicationId, interviewId, cancellationToken);

    /// <summary>
    /// Schedules an interview (Applied or Interviewing applications only). The first one moves the application to
    /// Interviewing. 409 if another pending interview of the application starts in the same minute.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<InterviewDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<InterviewDto>> Schedule(
        Guid applicationId, ScheduleInterviewRequest request, CancellationToken cancellationToken)
    {
        var interview = await interviews.ScheduleAsync(applicationId, request, cancellationToken);
        return CreatedAtRoute(nameof(GetInterview), new { applicationId, interviewId = interview.Id }, interview);
    }

    /// <summary>Replaces the type, time, location and notes of a pending interview on an open application.</summary>
    [HttpPut("{interviewId:guid}")]
    [ProducesResponseType<InterviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<InterviewDto> Update(
        Guid applicationId, Guid interviewId, UpdateInterviewRequest request, CancellationToken cancellationToken) =>
        interviews.UpdateAsync(applicationId, interviewId, request, cancellationToken);

    /// <summary>Records the outcome (Passed, Failed or Cancelled) of a pending interview. It can only be set once.</summary>
    [HttpPost("{interviewId:guid}/outcome")]
    [ProducesResponseType<InterviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<InterviewDto> RecordOutcome(
        Guid applicationId, Guid interviewId, RecordInterviewOutcomeRequest request, CancellationToken cancellationToken) =>
        interviews.RecordOutcomeAsync(applicationId, interviewId, request, cancellationToken);

    /// <summary>
    /// Deletes an interview entered by mistake (open applications only). To record that it didn't happen, set its
    /// outcome to Cancelled instead.
    /// </summary>
    [HttpDelete("{interviewId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid applicationId, Guid interviewId, CancellationToken cancellationToken)
    {
        await interviews.DeleteAsync(applicationId, interviewId, cancellationToken);
        return NoContent();
    }
}
