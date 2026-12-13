using JobTracker.Application.Notes;
using Microsoft.AspNetCore.Mvc;

namespace JobTracker.API.Controllers;

/// <summary>
/// The timestamped note log of a job application. Notes can be added, edited and deleted on closed applications too.
/// (<c>PUT /api/applications/{id}/notes</c>, on <see cref="JobApplicationsController"/>, sets the application's single
/// free-text <c>notes</c> field instead.)
/// </summary>
[ApiController]
[Route("api/applications/{applicationId:guid}/notes")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class ApplicationNotesController(IApplicationNoteService notes) : ControllerBase
{
    /// <summary>Lists the application's notes, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ApplicationNoteDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<ApplicationNoteDto>> List(Guid applicationId, CancellationToken cancellationToken) =>
        notes.ListAsync(applicationId, cancellationToken);

    [HttpGet("{noteId:guid}", Name = nameof(GetNote))]
    [ProducesResponseType<ApplicationNoteDto>(StatusCodes.Status200OK)]
    public Task<ApplicationNoteDto> GetNote(Guid applicationId, Guid noteId, CancellationToken cancellationToken) =>
        notes.GetAsync(applicationId, noteId, cancellationToken);

    [HttpPost]
    [ProducesResponseType<ApplicationNoteDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApplicationNoteDto>> Add(
        Guid applicationId, ApplicationNoteRequest request, CancellationToken cancellationToken)
    {
        var note = await notes.AddAsync(applicationId, request, cancellationToken);
        return CreatedAtRoute(nameof(GetNote), new { applicationId, noteId = note.Id }, note);
    }

    [HttpPut("{noteId:guid}")]
    [ProducesResponseType<ApplicationNoteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ApplicationNoteDto> Update(
        Guid applicationId, Guid noteId, ApplicationNoteRequest request, CancellationToken cancellationToken) =>
        notes.UpdateAsync(applicationId, noteId, request, cancellationToken);

    [HttpDelete("{noteId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid applicationId, Guid noteId, CancellationToken cancellationToken)
    {
        await notes.DeleteAsync(applicationId, noteId, cancellationToken);
        return NoContent();
    }
}
