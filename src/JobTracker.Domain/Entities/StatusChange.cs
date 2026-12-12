using JobTracker.Domain.Common;
using JobTracker.Domain.Enums;

namespace JobTracker.Domain.Entities;

/// <summary>An audit record of a single status transition on a job application.</summary>
public class StatusChange : BaseEntity
{
    public Guid JobApplicationId { get; private set; }
    public ApplicationStatus? FromStatus { get; private set; }
    public ApplicationStatus ToStatus { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }
    public string? Note { get; private set; }

    private StatusChange() { } // EF Core

    internal StatusChange(Guid jobApplicationId, ApplicationStatus? from, ApplicationStatus to, string? note)
    {
        JobApplicationId = jobApplicationId;
        FromStatus = from;
        ToStatus = to;
        ChangedAtUtc = DateTime.UtcNow;
        Note = note;
    }
}
