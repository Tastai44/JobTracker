using JobTracker.Domain.Common;

namespace JobTracker.Domain.Entities;

/// <summary>
/// A timestamped note in a job application's log, e.g. a recruiter call or a follow-up reminder.
/// Managed only through its <see cref="JobApplication"/>.
/// </summary>
public class ApplicationNote : BaseEntity
{
    public const int ContentMaxLength = 4000;

    public Guid JobApplicationId { get; private set; }
    public string Content { get; private set; } = null!;

    private ApplicationNote() { } // EF Core

    internal ApplicationNote(Guid jobApplicationId, string content)
    {
        JobApplicationId = jobApplicationId;
        Content = Guard.Required(content, nameof(Content), ContentMaxLength);
    }

    internal void Edit(string content)
    {
        Content = Guard.Required(content, nameof(Content), ContentMaxLength);
        Touch();
    }
}
