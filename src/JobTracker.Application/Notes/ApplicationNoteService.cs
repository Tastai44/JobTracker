using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Notes;

public interface IApplicationNoteService
{
    Task<IReadOnlyList<ApplicationNoteDto>> ListAsync(Guid applicationId, CancellationToken cancellationToken = default);
    Task<ApplicationNoteDto> GetAsync(Guid applicationId, Guid noteId, CancellationToken cancellationToken = default);
    Task<ApplicationNoteDto> AddAsync(Guid applicationId, ApplicationNoteRequest request, CancellationToken cancellationToken = default);
    Task<ApplicationNoteDto> UpdateAsync(Guid applicationId, Guid noteId, ApplicationNoteRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid applicationId, Guid noteId, CancellationToken cancellationToken = default);
}

/// <remarks>
/// Notes belong to the <see cref="JobApplication"/> aggregate and are changed through it. Applications are filtered
/// to the current user, so another user's application or note is reported as not found.
/// </remarks>
public sealed class ApplicationNoteService(
    IApplicationDbContext db,
    IValidator<ApplicationNoteRequest> validator) : IApplicationNoteService
{
    /// <summary>Newest first.</summary>
    public async Task<IReadOnlyList<ApplicationNoteDto>> ListAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(applicationId, tracking: false, cancellationToken);
        return application.NoteLog.OrderByDescending(n => n.CreatedAtUtc).Select(ToDto).ToList();
    }

    public async Task<ApplicationNoteDto> GetAsync(Guid applicationId, Guid noteId, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(applicationId, tracking: false, cancellationToken);
        return ToDto(Find(application, noteId));
    }

    public async Task<ApplicationNoteDto> AddAsync(
        Guid applicationId, ApplicationNoteRequest request, CancellationToken cancellationToken = default)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);

        var note = application.AddNote(request.Content);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(applicationId, note.Id, cancellationToken); // as stored (PostgreSQL keeps microseconds)
    }

    public async Task<ApplicationNoteDto> UpdateAsync(
        Guid applicationId, Guid noteId, ApplicationNoteRequest request, CancellationToken cancellationToken = default)
    {
        await validator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);
        var note = Find(application, noteId);

        application.EditNote(noteId, request.Content);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(applicationId, note.Id, cancellationToken); // as stored (PostgreSQL keeps microseconds)
    }

    public async Task DeleteAsync(Guid applicationId, Guid noteId, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);
        Find(application, noteId);

        application.RemoveNote(noteId);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<JobApplication> LoadAsync(Guid applicationId, bool tracking, CancellationToken cancellationToken)
    {
        IQueryable<JobApplication> query = db.JobApplications.Include(a => a.NoteLog);
        if (!tracking)
            query = query.AsNoTracking();

        return await query.SingleOrDefaultAsync(a => a.Id == applicationId, cancellationToken)
            ?? throw new NotFoundException(nameof(JobApplication), applicationId);
    }

    private static ApplicationNote Find(JobApplication application, Guid noteId) =>
        application.NoteLog.FirstOrDefault(n => n.Id == noteId)
        ?? throw new NotFoundException("Note", noteId);

    private static ApplicationNoteDto ToDto(ApplicationNote n) => new(n.Id, n.Content, n.CreatedAtUtc, n.UpdatedAtUtc);
}
