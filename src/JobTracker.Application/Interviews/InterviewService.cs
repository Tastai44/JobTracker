using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Application.JobApplications;
using JobTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Interviews;

public interface IInterviewService
{
    Task<IReadOnlyList<InterviewDto>> ListAsync(Guid applicationId, CancellationToken cancellationToken = default);
    Task<InterviewDto> GetAsync(Guid applicationId, Guid interviewId, CancellationToken cancellationToken = default);
    Task<InterviewDto> ScheduleAsync(Guid applicationId, ScheduleInterviewRequest request, CancellationToken cancellationToken = default);
    Task<InterviewDto> UpdateAsync(Guid applicationId, Guid interviewId, UpdateInterviewRequest request, CancellationToken cancellationToken = default);
    Task<InterviewDto> RecordOutcomeAsync(Guid applicationId, Guid interviewId, RecordInterviewOutcomeRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid applicationId, Guid interviewId, CancellationToken cancellationToken = default);
}

/// <remarks>
/// Interviews belong to the <see cref="JobApplication"/> aggregate: every change loads the application and goes
/// through it, so its rules (status, applied date, clashes, closed applications) always apply. Applications are
/// filtered to the current user, so another user's application or interview is reported as not found.
/// </remarks>
public sealed class InterviewService(
    IApplicationDbContext db,
    IValidator<ScheduleInterviewRequest> scheduleValidator,
    IValidator<UpdateInterviewRequest> updateValidator,
    IValidator<RecordInterviewOutcomeRequest> outcomeValidator) : IInterviewService
{
    public async Task<IReadOnlyList<InterviewDto>> ListAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(applicationId, tracking: false, cancellationToken);
        return application.Interviews.OrderBy(i => i.ScheduledAtUtc).Select(ToDto).ToList();
    }

    public async Task<InterviewDto> GetAsync(Guid applicationId, Guid interviewId, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(applicationId, tracking: false, cancellationToken);
        return ToDto(Find(application, interviewId));
    }

    public async Task<InterviewDto> ScheduleAsync(
        Guid applicationId, ScheduleInterviewRequest request, CancellationToken cancellationToken = default)
    {
        await scheduleValidator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);

        var interview = application.ScheduleInterview(request.Type, request.ScheduledAtUtc, request.Location, request.Notes);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(applicationId, interview.Id, cancellationToken); // as stored (PostgreSQL keeps microseconds)
    }

    public async Task<InterviewDto> UpdateAsync(
        Guid applicationId, Guid interviewId, UpdateInterviewRequest request, CancellationToken cancellationToken = default)
    {
        await updateValidator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);
        var interview = Find(application, interviewId);

        application.UpdateInterview(interviewId, request.Type, request.ScheduledAtUtc, request.Location, request.Notes);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(applicationId, interview.Id, cancellationToken); // as stored (PostgreSQL keeps microseconds)
    }

    public async Task<InterviewDto> RecordOutcomeAsync(
        Guid applicationId, Guid interviewId, RecordInterviewOutcomeRequest request, CancellationToken cancellationToken = default)
    {
        await outcomeValidator.ValidateAndThrowAsync(request, cancellationToken);
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);
        var interview = Find(application, interviewId);

        application.RecordInterviewOutcome(interviewId, request.Outcome, request.Notes);
        await db.SaveChangesAsync(cancellationToken);

        return await GetAsync(applicationId, interview.Id, cancellationToken); // as stored (PostgreSQL keeps microseconds)
    }

    public async Task DeleteAsync(Guid applicationId, Guid interviewId, CancellationToken cancellationToken = default)
    {
        var application = await LoadAsync(applicationId, tracking: true, cancellationToken);
        Find(application, interviewId);

        application.RemoveInterview(interviewId);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<JobApplication> LoadAsync(Guid applicationId, bool tracking, CancellationToken cancellationToken)
    {
        IQueryable<JobApplication> query = db.JobApplications.Include(a => a.Interviews);
        if (!tracking)
            query = query.AsNoTracking();

        return await query.SingleOrDefaultAsync(a => a.Id == applicationId, cancellationToken)
            ?? throw new NotFoundException(nameof(JobApplication), applicationId);
    }

    private static Interview Find(JobApplication application, Guid interviewId) =>
        application.Interviews.FirstOrDefault(i => i.Id == interviewId)
        ?? throw new NotFoundException(nameof(Interview), interviewId);

    internal static InterviewDto ToDto(Interview i) =>
        new(i.Id, i.Type, i.ScheduledAtUtc, i.Location, i.Notes, i.Outcome);
}
