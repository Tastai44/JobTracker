using JobTracker.Domain.Common;
using JobTracker.Domain.Enums;

namespace JobTracker.Domain.Entities;

public class Interview : BaseEntity
{
    public const int LocationMaxLength = 300;
    public const int NotesMaxLength = 4000;

    public Guid JobApplicationId { get; private set; }
    public InterviewType Type { get; private set; }
    public DateTime ScheduledAtUtc { get; private set; }
    public string? Location { get; private set; }
    public string? Notes { get; private set; }
    public InterviewOutcome Outcome { get; private set; } = InterviewOutcome.Pending;

    public bool IsPending => Outcome == InterviewOutcome.Pending;

    private Interview() { } // EF Core

    internal Interview(Guid jobApplicationId, InterviewType type, DateTime scheduledAtUtc, string? location, string? notes)
    {
        JobApplicationId = jobApplicationId;
        Apply(type, scheduledAtUtc, location, notes);
    }

    internal void Reschedule(DateTime scheduledAtUtc)
    {
        EnsurePending("reschedule");
        ScheduledAtUtc = scheduledAtUtc;
        Touch();
    }

    internal void Update(InterviewType type, DateTime scheduledAtUtc, string? location, string? notes)
    {
        EnsurePending("edit");
        Apply(type, scheduledAtUtc, location, notes);
        Touch();
    }

    internal void RecordOutcome(InterviewOutcome outcome, string? notes)
    {
        Guard.DefinedEnum(outcome, nameof(Outcome));
        if (outcome == InterviewOutcome.Pending)
            throw new DomainException("Outcome must be Passed, Failed or Cancelled.");
        EnsurePending("record an outcome for");

        Outcome = outcome;
        if (notes is not null)
            Notes = Guard.Optional(notes, nameof(Notes), NotesMaxLength);
        Touch();
    }

    private void Apply(InterviewType type, DateTime scheduledAtUtc, string? location, string? notes)
    {
        Type = Guard.DefinedEnum(type, nameof(Type));
        ScheduledAtUtc = scheduledAtUtc;
        Location = Guard.Optional(location, nameof(Location), LocationMaxLength);
        Notes = Guard.Optional(notes, nameof(Notes), NotesMaxLength);
    }

    private void EnsurePending(string action)
    {
        if (!IsPending)
            throw new BusinessConflictException($"Cannot {action} an interview that is already {Outcome}.");
    }
}
