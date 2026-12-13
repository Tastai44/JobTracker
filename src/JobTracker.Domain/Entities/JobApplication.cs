using JobTracker.Domain.Common;
using JobTracker.Domain.Enums;
using JobTracker.Domain.ValueObjects;

namespace JobTracker.Domain.Entities;

/// <summary>
/// Aggregate root: a single job the user is tracking, from wishlist through to a final outcome.
/// All changes to its interviews and status history go through this class.
/// </summary>
public class JobApplication : BaseEntity
{
    public const int JobTitleMaxLength = 200;
    public const int LocationMaxLength = 200;
    public const int NotesMaxLength = 4000;

    private static readonly IReadOnlyDictionary<ApplicationStatus, ApplicationStatus[]> AllowedTransitions =
        new Dictionary<ApplicationStatus, ApplicationStatus[]>
        {
            [ApplicationStatus.Wishlist] = [ApplicationStatus.Applied, ApplicationStatus.Withdrawn],
            [ApplicationStatus.Applied] = [ApplicationStatus.Interviewing, ApplicationStatus.Offer, ApplicationStatus.Rejected, ApplicationStatus.Withdrawn],
            [ApplicationStatus.Interviewing] = [ApplicationStatus.Offer, ApplicationStatus.Rejected, ApplicationStatus.Withdrawn],
            [ApplicationStatus.Offer] = [ApplicationStatus.Accepted, ApplicationStatus.Declined, ApplicationStatus.Rejected],
            [ApplicationStatus.Accepted] = [],
            [ApplicationStatus.Declined] = [],
            [ApplicationStatus.Rejected] = [],
            [ApplicationStatus.Withdrawn] = [],
        };

    private readonly List<Interview> _interviews = [];
    private readonly List<StatusChange> _statusHistory = [];

    /// <summary>The user who owns this application. Set once at creation; always the same as its company's owner.</summary>
    public Guid OwnerId { get; private set; }

    public Guid CompanyId { get; private set; }
    public string JobTitle { get; private set; } = null!;
    public string? JobUrl { get; private set; }
    public string? Location { get; private set; }
    public WorkMode WorkMode { get; private set; }
    public EmploymentType EmploymentType { get; private set; }
    public SalaryRange? Salary { get; private set; }
    public string? Notes { get; private set; }
    public ApplicationStatus Status { get; private set; }
    public DateOnly? AppliedOn { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }

    public IReadOnlyCollection<Interview> Interviews => _interviews.AsReadOnly();
    public IReadOnlyCollection<StatusChange> StatusHistory => _statusHistory.AsReadOnly();

    public bool IsClosed => IsTerminal(Status);

    private JobApplication() { } // EF Core

    public static JobApplication Create(
        Guid ownerId,
        Guid companyId,
        string jobTitle,
        string? jobUrl = null,
        string? location = null,
        WorkMode workMode = WorkMode.Unspecified,
        EmploymentType employmentType = EmploymentType.Unspecified,
        SalaryRange? salary = null,
        string? notes = null)
    {
        var application = new JobApplication
        {
            OwnerId = Guard.RequiredId(ownerId, nameof(OwnerId)),
            Status = ApplicationStatus.Wishlist,
        };
        application.ApplyDetails(companyId, jobTitle, jobUrl, location, workMode, employmentType);
        application.Salary = salary;
        application.Notes = Guard.Optional(notes, nameof(Notes), NotesMaxLength);
        application._statusHistory.Add(new StatusChange(application.Id, null, ApplicationStatus.Wishlist, null));
        return application;
    }

    public static bool IsTerminal(ApplicationStatus status) =>
        status is ApplicationStatus.Accepted or ApplicationStatus.Declined
            or ApplicationStatus.Rejected or ApplicationStatus.Withdrawn;

    public static bool CanTransition(ApplicationStatus from, ApplicationStatus to) =>
        AllowedTransitions.TryGetValue(from, out var targets) && targets.Contains(to);

    public void UpdateDetails(
        Guid companyId,
        string jobTitle,
        string? jobUrl,
        string? location,
        WorkMode workMode,
        EmploymentType employmentType)
    {
        EnsureOpen("edit");
        ApplyDetails(companyId, jobTitle, jobUrl, location, workMode, employmentType);
        Touch();
    }

    public void SetSalary(SalaryRange? salary)
    {
        EnsureOpen("edit");
        Salary = salary;
        Touch();
    }

    /// <summary>Notes stay editable after the application is closed, e.g. for feedback or reflections.</summary>
    public void UpdateNotes(string? notes)
    {
        Notes = Guard.Optional(notes, nameof(Notes), NotesMaxLength);
        Touch();
    }

    /// <summary>Moves a wishlist item to Applied, recording the date it was submitted.</summary>
    public void MarkAsApplied(DateOnly appliedOn, string? note = null)
    {
        TransitionTo(ApplicationStatus.Applied, note);
        AppliedOn = appliedOn;
    }

    public void ChangeStatus(ApplicationStatus newStatus, string? note = null)
    {
        TransitionTo(newStatus, note);
        if (newStatus == ApplicationStatus.Applied)
            AppliedOn ??= DateOnly.FromDateTime(DateTime.UtcNow);
    }

    public Interview ScheduleInterview(
        InterviewType type,
        DateTime scheduledAtUtc,
        string? location = null,
        string? notes = null)
    {
        if (Status is not (ApplicationStatus.Applied or ApplicationStatus.Interviewing))
            throw new DomainException($"Interviews can only be scheduled for Applied or Interviewing applications (current status: {Status}).");
        EnsureNotBeforeApplied(scheduledAtUtc);

        var interview = new Interview(Id, type, scheduledAtUtc, location, notes);
        _interviews.Add(interview);

        if (Status == ApplicationStatus.Applied)
            TransitionTo(ApplicationStatus.Interviewing, "First interview scheduled.");
        else
            Touch();

        return interview;
    }

    public void RescheduleInterview(Guid interviewId, DateTime scheduledAtUtc)
    {
        EnsureOpen("reschedule an interview for");
        EnsureNotBeforeApplied(scheduledAtUtc);
        FindInterview(interviewId).Reschedule(scheduledAtUtc);
        Touch();
    }

    public void RecordInterviewOutcome(Guid interviewId, InterviewOutcome outcome, string? notes = null)
    {
        FindInterview(interviewId).RecordOutcome(outcome, notes);
        Touch();
    }

    private void TransitionTo(ApplicationStatus newStatus, string? note)
    {
        Guard.DefinedEnum(newStatus, "Status");
        if (newStatus == Status)
            throw new DomainException($"Application is already {Status}.");
        if (!CanTransition(Status, newStatus))
            throw new DomainException($"Cannot change status from {Status} to {newStatus}.");

        var trimmedNote = Guard.Optional(note, "Note", NotesMaxLength);
        _statusHistory.Add(new StatusChange(Id, Status, newStatus, trimmedNote));
        Status = newStatus;

        if (IsTerminal(newStatus))
        {
            ClosedAtUtc = DateTime.UtcNow;
            foreach (var interview in _interviews.Where(i => i.IsPending))
                interview.RecordOutcome(InterviewOutcome.Cancelled, null);
        }

        Touch();
    }

    private void ApplyDetails(
        Guid companyId,
        string jobTitle,
        string? jobUrl,
        string? location,
        WorkMode workMode,
        EmploymentType employmentType)
    {
        CompanyId = Guard.RequiredId(companyId, nameof(CompanyId));
        JobTitle = Guard.Required(jobTitle, nameof(JobTitle), JobTitleMaxLength);
        JobUrl = Guard.OptionalHttpUrl(jobUrl, nameof(JobUrl));
        Location = Guard.Optional(location, nameof(Location), LocationMaxLength);
        WorkMode = Guard.DefinedEnum(workMode, nameof(WorkMode));
        EmploymentType = Guard.DefinedEnum(employmentType, nameof(EmploymentType));
    }

    private Interview FindInterview(Guid interviewId) =>
        _interviews.FirstOrDefault(i => i.Id == interviewId)
        ?? throw new DomainException($"Interview {interviewId} was not found on this application.");

    private void EnsureOpen(string action)
    {
        if (IsClosed)
            throw new DomainException($"Cannot {action} an application that is {Status}.");
    }

    private void EnsureNotBeforeApplied(DateTime scheduledAtUtc)
    {
        if (AppliedOn is { } applied && DateOnly.FromDateTime(scheduledAtUtc) < applied)
            throw new DomainException("An interview cannot be scheduled before the application date.");
    }
}
